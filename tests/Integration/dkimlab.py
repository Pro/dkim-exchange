"""Mail helper for integration tests in a lab without internet or DNS.

  sink    receive mail on an SMTP port and store every message unchanged
  send    send a set of test messages
  verify  check the DKIM signatures of the stored messages

The signatures are checked with dkimpy, which shares no code with MimeKit, the library that the agent
signs with. Needs Python 3.9 or later and: pip install aiosmtpd dkimpy

See docs/Integration-Test-Edge.md for how to use it.
"""
import argparse
import csv
import getpass
import re
import smtplib
import sys
import time
import uuid
from concurrent.futures import ThreadPoolExecutor
from email import message_from_bytes, policy
from email.message import EmailMessage
from email.utils import formatdate
from pathlib import Path


# ---------------------------------------------------------------- sink

def sink(args):
    from aiosmtpd.controller import Controller

    folder = Path(args.dir)
    folder.mkdir(parents=True, exist_ok=True)

    class Handler:
        async def handle_DATA(self, server, session, envelope):
            name = "%d-%s.eml" % (time.time_ns(), uuid.uuid4().hex[:8])
            (folder / name).write_bytes(envelope.original_content)
            print("%s  from %s to %s" % (name, envelope.mail_from, ", ".join(envelope.rcpt_tos)), flush=True)
            return "250 Stored"

    controller = Controller(Handler(), hostname=args.listen, port=args.port, data_size_limit=100 * 1024 * 1024)
    controller.start()
    print("Listening on %s:%d, storing in %s. Press Ctrl+C to stop." % (args.listen, args.port, folder), flush=True)
    try:
        while True:
            time.sleep(1)
    except KeyboardInterrupt:
        controller.stop()


# ---------------------------------------------------------------- send

def build(kind, args):
    """Build a test message. Each kind stresses something that could break a body hash."""
    msg = EmailMessage(policy=policy.SMTP)
    msg["From"] = args.header_from or args.mail_from
    msg["To"] = args.to
    msg["Subject"] = "[%s] %s" % (args.run, kind)
    msg["Date"] = formatdate(localtime=True)
    domain = args.mail_from.rpartition("@")[2] or "lab.invalid"
    msg["Message-ID"] = "<%s@%s>" % (uuid.uuid4(), domain)

    if kind == "plain":
        msg.set_content("Plain text.\n\n.A line that starts with a dot\nTrailing spaces   \n\n\n")
    elif kind == "html":
        msg.set_content("Text part.\n")
        msg.add_alternative("<html><body><p>HTML part, caf\u00e9</p></body></html>\n", subtype="html")
    elif kind == "utf8":
        msg.replace_header("Subject", "[%s] utf8 za\u017c\u00f3\u0142\u0107 g\u0119\u015bl\u0105 ja\u017a\u0144" % args.run)
        msg.set_content("Za\u017c\u00f3\u0142\u0107 g\u0119\u015bl\u0105 ja\u017a\u0144\n", cte="8bit")
    elif kind == "attachment":
        msg.set_content("See the attachment.\n")
        msg.add_attachment(bytes(range(256)) * args.size_kb * 4, maintype="application", subtype="octet-stream", filename="data.bin")
    elif kind == "longheader":
        msg.replace_header("Subject", "[%s] longheader %s" % (args.run, "word " * 60))
        msg.set_content("A subject that has to be folded.\n")
    else:
        raise ValueError(kind)
    return msg["Message-ID"], msg.as_bytes()


KINDS = ["plain", "html", "utf8", "attachment", "longheader"]


def send(args):
    password = getpass.getpass("Password for %s: " % args.user) if args.user else None

    def connect():
        smtp = smtplib.SMTP(args.host, args.port, timeout=60)
        smtp.ehlo()
        if args.user:
            # The Edge server's certificate is self-signed in a lab, so it isn't checked
            smtp.starttls()
            smtp.ehlo()
            smtp.login(args.user, password)
        return smtp

    def send_some(messages):
        results = []
        smtp = connect()
        for kind, message_id, raw in messages:
            options = ["BODY=8BITMIME"] if smtp.has_extn("8bitmime") else []
            try:
                smtp.sendmail(args.mail_from, [args.to], raw, mail_options=options)
                results.append((message_id, kind, "accepted"))
            except smtplib.SMTPException as ex:
                results.append((message_id, kind, "refused: %s" % ex))
                smtp.close()
                smtp = connect()
        smtp.quit()
        return results

    if args.eml:
        # SMTP needs CRLF. openssl on Windows writes CR CR LF.
        raw = re.sub(rb"\r*\n", b"\r\n", Path(args.eml).read_bytes())
        message_id = message_from_bytes(raw)["Message-ID"]
        if not message_id:
            sys.exit("The file needs a Message-ID header, so that verify can find the message again.")
        messages = [("file", message_id.strip(), raw)]
    else:
        kinds = KINDS if args.kind == "all" else [args.kind]
        messages = [(kind,) + build(kind, args) for _ in range(args.count) for kind in kinds]

    start = time.time()
    parts = [messages[i::args.connections] for i in range(args.connections)]
    with ThreadPoolExecutor(args.connections) as pool:
        results = [row for part in pool.map(send_some, [p for p in parts if p]) for row in part]

    with open(args.log, "a", newline="", encoding="utf-8") as file:
        csv.writer(file).writerows([args.run] + list(row) for row in results)

    refused = [row for row in results if row[2] != "accepted"]
    print("%d accepted, %d refused in %.1f s" % (len(results) - len(refused), len(refused), time.time() - start))
    for row in refused[:5]:
        print("  %s %s" % (row[1], row[2]))
    return 1 if refused else 0


# ---------------------------------------------------------------- verify

def check(raw, records):
    """Return a list of (domain, selector, algorithm, valid) for each DKIM signature."""
    import dkim

    def lookup(name, timeout=5):
        return records.get(name.decode().rstrip(".").lower())

    signatures = message_from_bytes(raw).get_all("DKIM-Signature") or []
    results = []
    for index, header in enumerate(signatures):
        tags = dict(part.strip().split("=", 1) for part in "".join(header.split()).split(";") if "=" in part)
        try:
            valid = dkim.DKIM(raw).verify(idx=index, dnsfunc=lookup)
        except dkim.DKIMException as ex:
            valid = False
            print("  %s" % ex)
        results.append((tags.get("d"), tags.get("s"), tags.get("a"), valid))
    return results


def verify(args):
    records = {}
    for item in args.dns or []:
        name, _, path = item.partition("=")
        records[name.rstrip(".").lower()] = "".join(Path(path).read_text(encoding="utf-8-sig").split("\n")).strip().encode()

    with open(args.log, newline="", encoding="utf-8") as file:
        expected = {row[1]: row[2] for row in csv.reader(file) if row[0] == args.run and row[3] == "accepted"}
    if not expected:
        sys.exit("No accepted messages for run %s in %s" % (args.run, args.log))

    def load():
        received = {}
        for path in sorted(Path(args.dir).glob("*.eml")):
            raw = path.read_bytes()
            message_id = (message_from_bytes(raw)["Message-ID"] or "").strip()
            if message_id in expected:
                received.setdefault(message_id, []).append((path, raw))
        return received

    # Wait until everything has arrived, at most --wait seconds
    deadline = time.time() + args.wait
    received = load()
    while len(received) < len(expected) and time.time() < deadline:
        time.sleep(1)
        received = load()

    counts = {"valid": 0, "INVALID": 0, "unsigned": 0, "several signatures": 0}
    details = args.details or len(expected) <= 20
    for message_id, copies in received.items():
        path, raw = copies[0]
        results = check(raw, records)
        if not results:
            state = "unsigned"
        elif len(results) > 1:
            state = "several signatures"
        else:
            state = "valid" if results[0][3] else "INVALID"
        counts[state] += 1
        if details or state == "INVALID":
            info = " ".join("d=%s s=%s a=%s" % r[:3] for r in results)
            print("%-20s %-11s %s  %s" % (state, expected[message_id], path.name, info))

    missing = [m for m in expected if m not in received]
    duplicates = sum(len(copies) > 1 for copies in received.values())
    print("Run %s: sent %d, received %d, missing %d, duplicates %d" % (args.run, len(expected), len(received), len(missing), duplicates))
    print("  " + ", ".join("%s %d" % item for item in counts.items()))
    for message_id in missing[:5]:
        print("  missing: %s %s" % (expected[message_id], message_id))

    wanted = {"signed": "valid", "unsigned": "unsigned"}[args.expect]
    passed = counts[wanted] == len(expected) and not duplicates
    print("PASS" if passed else "FAIL")
    return 0 if passed else 1


def main():
    parser = argparse.ArgumentParser(description="Mail helper for integration tests without internet or DNS")
    commands = parser.add_subparsers(dest="command", required=True)

    p = commands.add_parser("sink", help="receive and store mail")
    p.add_argument("--listen", default="0.0.0.0")
    p.add_argument("--port", type=int, default=25)
    p.add_argument("--dir", default="received")
    p.set_defaults(run_command=sink)

    p = commands.add_parser("send", help="send test messages")
    p.add_argument("--run", required=True, help="ID of the test, for example S-01")
    p.add_argument("--host", required=True)
    p.add_argument("--port", type=int, default=25)
    p.add_argument("--from", dest="mail_from", required=True, help="envelope sender")
    p.add_argument("--header-from", help="From header, if different from the envelope sender")
    p.add_argument("--to", required=True)
    p.add_argument("--kind", choices=KINDS + ["all"], default="all")
    p.add_argument("--eml", help="send this file instead; only line endings are corrected")
    p.add_argument("--count", type=int, default=1, help="how many of each kind")
    p.add_argument("--size-kb", type=int, default=64, help="size of the attachment")
    p.add_argument("--connections", type=int, default=1)
    p.add_argument("--user", help="sign in after STARTTLS; asks for the password")
    p.add_argument("--log", default="sent.csv")
    p.set_defaults(run_command=send)

    p = commands.add_parser("verify", help="check the stored messages")
    p.add_argument("--run", required=True)
    p.add_argument("--expect", choices=["signed", "unsigned"], required=True)
    p.add_argument("--dns", action="append", metavar="NAME=FILE", help="DNS name and a text file with its TXT record")
    p.add_argument("--dir", default="received")
    p.add_argument("--log", default="sent.csv")
    p.add_argument("--wait", type=int, default=60)
    p.add_argument("--details", action="store_true")
    p.set_defaults(run_command=verify)

    args = parser.parse_args()
    sys.exit(args.run_command(args))


if __name__ == "__main__":
    main()
