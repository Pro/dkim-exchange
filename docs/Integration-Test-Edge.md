# Integration test on a standalone Edge Transport server

A test of a release on a real Exchange Server, with the agent running inside the Edge Transport service.

**Disconnected** means two things here:

* The Edge server has **no Edge Subscription**. It isn't linked to an Exchange organization, and its connectors and accepted domains are set up by hand.
* The lab has **no internet and no public DNS**. A second machine plays the Mailbox server, the internet and the receiving mail server.

Status: written for version 3.5.2. **This scenario has not been run on an Exchange server yet.** The mail helper was tested, and its signature check was tried on messages signed with the agent's code from the 3.5.2 package. Points that need confirming on a real server are marked **(confirm)**. Correct this page after the first run.

## Why test this configuration

* Most of the automated tests run without Exchange. They can't show that the agent loads, that the event it uses fires on the Edge role, or that Exchange leaves the message alone after signing.
* The sender check (`RequireInternalSender`) behaves differently here. Exchange passes its internal headers between Mailbox and Edge servers [only if there is an Edge Subscription](https://learn.microsoft.com/exchange/architecture/edge-transport-servers/edge-subscriptions). Without one, the Edge server decides by itself whether a sender is internal, based on the connector that the mail came in through.

Not covered: the Mailbox role, a subscribed Edge server, TNEF messages, hybrid mail flow, and delivery to real mail providers.

## 1. Lab

| Machine | Role | Example |
|---|---|---|
| `EDGE01` | Exchange Server SE, Edge Transport role, not domain-joined | `edge01.lab.test`, 10.0.0.10 ("outside") and 10.0.0.11 ("inside") |
| `LAB01` | Sends test mail, receives everything that Edge delivers, checks signatures | 10.0.0.20 |

```
            "inside" 10.0.0.11:25
LAB01 send ------------------------> EDGE01 ----------------> LAB01 sink
           ------------------------>  agent   10.0.0.20:25    (stores .eml files)
            "outside" 10.0.0.10:25
```

* `corp.test` is our own domain. Mail from it must be signed. `ext.test` is an outside domain.
* Use an isolated network. The configuration below relays mail from `LAB01` without a password.
* Never use a production server or a production key.

### Requirements

* `EDGE01`: Exchange Server SE RTM (15.2.2562.17) or later, with a supported Windows Server version. Run the whole scenario once for each Windows Server version that you use in production.
* Set the primary DNS suffix (`lab.test`) **before** you install Exchange. [Setup fails without it](https://learn.microsoft.com/exchange/plan-and-deploy/deployment-ref/ms-exch-setupreadiness-fqdnmissing), and it can't be changed afterwards.
* `LAB01`: Windows or Linux, with Python 3.9 or later and OpenSSL.

### Bring these files into the lab

Download them on a machine with internet access:

1. `dkim-exchange-<version>.zip` and `SHA256SUMS.txt` from the [releases page](https://github.com/ehlo-pl/dkim-exchange-transportagent/releases), and the same for the previous version (for test U-01).
2. [`tests/Integration/dkimlab.py`](../tests/Integration/dkimlab.py) from the tag that you are testing.
3. The Python packages. Use the same operating system and Python version as on `LAB01`:

   ```
   pip download aiosmtpd dkimpy -d wheels
   ```

## 2. Prepare LAB01

```
pip install --no-index --find-links wheels aiosmtpd dkimpy
python dkimlab.py sink --dir received
```

Leave the sink running, and use a second window in the same folder for the tests. Open TCP port 25 in the firewall of `LAB01`. The sink stores each message exactly as Edge delivered it.

The helper has two more commands. `send` sends test messages and records them in `sent.csv`. `verify` waits for them, checks every DKIM signature and prints `PASS` or `FAIL`. It also reports missing and duplicate messages. It checks with [dkimpy](https://pypi.org/project/dkimpy/), which shares no code with the library that the agent signs with, and reads the public key from a file instead of DNS.

`--kind all`, the default, sends five messages: plain text, HTML, 8-bit UTF-8, an attachment and a long subject.

## 3. Prepare EDGE01

Run everything in the Exchange Management Shell as administrator.

### Check the starting point

```powershell
Get-ExchangeServer | Format-List Name, ServerRole, AdminDisplayVersion
Get-EdgeSubscription        # must return nothing
Get-TransportAgent          # must not list "Exchange DkimSigner"
Get-Service MSExchangeTransport
```

### Domains and connectors

```powershell
New-AcceptedDomain -Name "Corp" -DomainName corp.test -DomainType Authoritative

# Mail leaving Edge goes to LAB01, both "to the internet" and "to the organization"
New-SendConnector -Name "To Internet" -Usage Internet -AddressSpaces "*" -DNSRoutingEnabled $false -SmartHosts 10.0.0.20 -SmartHostAuthMechanism None
New-SendConnector -Name "To Internal Org" -Usage Internal -AddressSpaces "--" -DNSRoutingEnabled $false -SmartHosts 10.0.0.20 -SmartHostAuthMechanism None

# Outside: anonymous senders, only to accepted domains
Set-ReceiveConnector "Default internal receive connector EDGE01" -Name "From Internet" -Bindings 10.0.0.10:25

# Inside: LAB01 plays a trusted Mailbox server
New-ReceiveConnector -Name "From Internal Org" -Custom -Bindings 10.0.0.11:25 -RemoteIPRanges 10.0.0.20 -AuthMechanism ExternalAuthoritative -PermissionGroups ExchangeServers
```

`"--"` stands for all accepted domains. The connectors follow Microsoft's [mail flow without EdgeSync](https://learn.microsoft.com/exchange/architecture/edge-transport-servers/configure-without-edgesync), with Externally Secured instead of Basic authentication. Test T-05 covers Basic authentication.

### Keep other things from disturbing the test

```powershell
# The spam filters would judge test mail, and Sender ID needs DNS
Set-ContentFilterConfig -Enabled $false
Set-SenderIdConfig -Enabled $false

# Edge accepts 600 messages per minute and client by default
Get-ReceiveConnector | Set-ReceiveConnector -MessageRateLimit unlimited

Restart-Service MSExchangeTransport
```

**Take a snapshot of the virtual machine now.** Go back to it whenever a test leaves the server in an unclear state.

### Baseline

Mail must flow before the agent is installed, otherwise later failures mean nothing.

```
python dkimlab.py send --run B-01 --host 10.0.0.11 --from a@corp.test --to b@ext.test
python dkimlab.py verify --run B-01 --expect unsigned
python dkimlab.py send --run B-02 --host 10.0.0.10 --from x@ext.test --to a@corp.test
python dkimlab.py verify --run B-02 --expect unsigned
```

If messages are missing, look at `Get-Queue | Format-List Identity, MessageCount, LastError`.

## 4. Useful commands during the tests

```powershell
# What the agent logged, newest first
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'Exchange DKIM' } -MaxEvents 20 |
    Format-List TimeCreated, LevelDisplayName, Message

# Event 1057 means the agent completed async work without Resume() on the worker thread
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'MSExchange Extensibility'; Id = 1057 } -MaxEvents 20 |
    Format-List TimeCreated, LevelDisplayName, Message

# Did the transport process end unexpectedly? Note the process ID and start time before a test and compare.
Get-Process EdgeTransport | Format-List Id, StartTime
```

The agent logs the warning about a sender that isn't internal **once per hour and domain**. Restart the transport service before each test that looks for this warning.

## 5. Installation

| ID | Do | Expect |
|---|---|---|
| I-01 | Compare `Get-FileHash .\dkim-exchange-<version>.zip` with `SHA256SUMS.txt`. | Same hash |
| I-02 | Remove the download mark with `Unblock-File .\dkim-exchange-<version>.zip`, then extract the zip into the folder next to it that Windows suggests. `Import-Module .\DkimSigner\DkimSigner.psd1`. | The module imports. `Get-Command -Module DkimSigner` lists the exported commands. |
| I-03 | Run `Install-DkimSigner -Path .\dkim-exchange-<version>.zip`. | The agent is registered and enabled. `C:\Program Files\Exchange DkimSigner` contains the module and does not contain `Configuration.DkimSigner.exe`. |
| I-04 | Run the checks below. | As described there |
| I-05 | `Import-Module DkimSigner` and `Get-DkimSignerConfig`. | The settings are returned, and there is no unhandled error. |

Checks for I-04:

```powershell
Get-TransportAgent "Exchange DkimSigner"     # Enabled: True
Get-TransportPipeline | Format-List          # the agent is listed at OnCategorizedMessage (confirm)
Get-Service MSExchangeTransport              # Running

# Only Administrators, SYSTEM and NETWORK SERVICE
icacls "C:\Program Files\Exchange DkimSigner\keys"

# The account that the transport service runs as. It must be able to read the keys.
Get-CimInstance Win32_Service -Filter "Name='MSExchangeTransport'" | Format-List Name, StartName
```

The agent must run after all other agents that change messages. Check the order, and if necessary move the agent to the end with `Set-TransportAgent "Exchange DkimSigner" -Priority <highest number>`.

## 6. Configure the agent

1. `New-DkimSignerKey -Path corp.test.pem -Bits 2048`, then `Set-DkimSignerDomain -Domain corp.test -Selector sel1 -PrivateKeyFile corp.test.pem`.
2. Copy the suggested DNS record into a text file, `sel1.txt`, and take it to `LAB01`. It starts with `v=DKIM1; k=rsa; p=`. `Test-DkimSignerDns` can't work in this lab.
3. `Set-DkimSignerConfig -Algorithm RsaSha256 -HeaderCanonicalization Relaxed -BodyCanonicalization Relaxed -RequireInternalSender $false`.

The event log must show "Exchange DKIM settings loaded" with "Number of domains: 1", without a restart of the service.

In the commands below, `DNS` stands for `--dns sel1._domainkey.corp.test=sel1.txt`.

## 7. Signing

| ID | Do on LAB01 | Expect |
|---|---|---|
| S-01 | `send --run S-01 --host 10.0.0.11 --from a@corp.test --to b@ext.test`<br>`verify --run S-01 --expect signed DNS` | PASS: 5 valid signatures |
| S-02 | `Set-DkimSignerConfig -HeaderCanonicalization Simple -BodyCanonicalization Simple`, then repeat as run S-02. Then set them back to Relaxed. | PASS. Simple is the stricter test: any change that Exchange makes after signing breaks it. |
| S-03 | Send an S/MIME-signed message (see below). | PASS, and OpenSSL reports "CMS Verification successful" |
| S-04 | `send --run S-04 --host 10.0.0.11 --from x@other.test --to b@ext.test`<br>`verify --run S-04 --expect unsigned` | PASS: a domain that isn't configured isn't signed |
| S-05 | `send --run S-05 --host 10.0.0.11 --from a@corp.test --to b@ext.test --kind attachment --size-kb 5000`<br>`verify --run S-05 --expect signed DNS` | PASS with an attachment of about 5 MB |
| S-06 | Note the process ID of `EdgeTransport`, then:<br>`send --run S-06 --host 10.0.0.11 --from a@corp.test --to b@ext.test --count 1000 --connections 10`<br>`verify --run S-06 --expect signed --wait 600 DNS` | PASS: 5,000 sent, 5,000 valid, none missing or duplicate. The process ID is unchanged. |
| S-07 | `send --run S-07 --host 10.0.0.11 --from a@corp.test --header-from boss@ext.test --to b@ext.test --kind plain`<br>`verify --run S-07 --expect signed DNS` | PASS, with `d=corp.test`. The agent signs for the envelope sender's domain. That is the intended design; see [Which mail is signed](Configuration.md#which-mail-is-signed). |

S-06 is the test for mix-ups between messages that are processed at the same time. There is no automated test for that.

### S/MIME message for S-03

On `LAB01`, in a Linux shell or Git Bash:

```bash
openssl req -x509 -newkey rsa:2048 -nodes -days 30 -subj "/CN=a@corp.test" \
  -addext "subjectAltName=email:a@corp.test" -addext "extendedKeyUsage=emailProtection" \
  -keyout smime.key -out smime.crt
printf 'Content-Type: text/plain; charset=utf-8\r\n\r\nSigned text.\r\n' > body.txt
{ printf 'Message-ID: <smime-1@corp.test>\r\nFrom: a@corp.test\r\nTo: b@ext.test\r\nSubject: [S-03] smime\r\nDate: %s\r\n' "$(date -R)"
  openssl cms -sign -in body.txt -signer smime.crt -inkey smime.key -md sha256 -crlfeol; } > smime.eml

python dkimlab.py send --run S-03 --host 10.0.0.11 --from a@corp.test --to b@ext.test --eml smime.eml
python dkimlab.py verify --run S-03 --expect signed --dns sel1._domainkey.corp.test=sel1.txt

# The S/MIME signature must still be valid after the DKIM signature was added
openssl cms -verify -in "$(grep -l 'smime-1@corp.test' received/*.eml)" -CAfile smime.crt -purpose any -out /dev/null
```

In Git Bash, write `-subj "//CN=a@corp.test"` with two slashes. Use a new Message-ID if you repeat the test.

## 8. Which senders are signed

These tests matter most in this configuration. Restart the transport service before each one, so that the warning can appear.

| ID | Setting | Do on LAB01 | Expect |
|---|---|---|---|
| T-01 | off | Spoofed mail from outside:<br>`send --run T-01 --host 10.0.0.10 --from a@corp.test --to victim@corp.test --kind plain`<br>`verify --run T-01 --expect signed DNS` | PASS. With the default setting the agent signs mail whose envelope domain is configured, even when Exchange marks the sender `Anonymous`. That default keeps printer and application relay mail signed; see [Which mail is signed](Configuration.md#which-mail-is-signed). The event log has a warning "was accepted for signing" with `AuthAs: Anonymous`. |
| T-02 | **on** | The same as run T-02, with `--expect unsigned` | PASS. The warning says "was NOT signed". |
| T-03 | **on** | Trusted connector:<br>`send --run T-03 --host 10.0.0.11 --from a@corp.test --to b@ext.test`<br>`verify --run T-03 --expect signed DNS` | PASS and no warning. This confirms that Edge marks mail from an Externally Secured connector as internal. **(confirm)** |
| T-04 | **on** | Mail through an anonymous relay (see below), run T-04, `--expect unsigned` | PASS, with the warning. The same mail sent with the setting off is signed. |
| T-05 | **on** | Mail through a connector with Basic authentication (see below), run T-05 | **Unknown. Record the result** and the `AuthAs` value, and describe it in [Configuration](Configuration.md#which-mail-is-signed). |

**If T-03 or T-05 goes out unsigned, administrators of such servers must not turn the setting on.** That is an important result, not a failed test run.

If Edge refuses the message in T-01, check the permissions of the "From Internet" connector. By default, anonymous senders may use an address in an accepted domain.

### Connector for T-04

```powershell
Set-ReceiveConnector "From Internal Org" -AuthMechanism Tls -PermissionGroups AnonymousUsers
Get-ReceiveConnector "From Internal Org" | Add-ADPermission -User "NT AUTHORITY\ANONYMOUS LOGON" -ExtendedRights "Ms-Exch-SMTP-Accept-Any-Recipient"
```

This is Microsoft's [anonymous relay](https://learn.microsoft.com/exchange/mail-flow/connectors/allow-anonymous-relay). If `Add-ADPermission` isn't available on the Edge role, skip T-04 and write that down **(confirm)**.

### Connector for T-05

Go back to the connector from section 3 first (remove and create it again), then add a second one on port 587:

```powershell
New-ReceiveConnector -Name "From Internal Org (Basic)" -Usage Internal -AuthMechanism Tls,BasicAuth,BasicAuthRequireTLS,ExchangeServer -Bindings 10.0.0.11:587 -RemoteIPRanges 10.0.0.20
```

Create a local user `mailrelay` on `EDGE01` and send with `--port 587 --user EDGE01\mailrelay`. The helper asks for the password. If Edge accepts the password but refuses the mail, record the SMTP error. It shows which permissions the account needs.

### See the header itself

`X-MS-Exchange-Organization-AuthAs` is removed before delivery, so it isn't in the stored messages. To see it, turn on pipeline tracing for one sender:

```powershell
Set-TransportService EDGE01 -PipelineTracingSenderAddress a@corp.test
Set-TransportService EDGE01 -PipelineTracingEnabled $true
(Get-TransportService EDGE01).PipelineTracingPath      # search the snapshots here for "AuthAs"
Set-TransportService EDGE01 -PipelineTracingEnabled $false
```

Turn it off again right after the test. It stores complete messages.

Set the option back to **off** before you continue.

## 9. Faults

Note the process ID of `EdgeTransport` before each test. Except where the service is restarted on purpose, **it must be the same afterwards**.

| ID | Do | Expect |
|---|---|---|
| F-01 | Start S-06 again as run F-01. While it is running, run `Set-DkimSignerConfig -LogLevel 3` about ten times. | PASS: every message is signed, none is missing. |
| F-02 | Make a copy of `settings.xml`. Cut off the end of the file in Notepad and save it. Send as run F-02. | The event log has an error "Keeping the previous settings". `--expect signed` passes. |
| F-03 | Leave the file broken and restart the transport service. Send as run F-03. | The service starts. `--expect unsigned` passes: mail flows, but without signatures, and an error is logged. |
| F-04 | Put the copy back. Don't restart. Send as run F-04. | "Exchange DKIM settings loaded" in the event log, and `--expect signed` passes |
| F-05 | Rename the key file, restart the service, send as run F-05. Then undo it and save the settings. | An error "private key ... wasn't found". `--expect unsigned` passes, and after undoing it, mail is signed again. |
| F-06 | Take away the access of the transport service: `icacls "C:\Program Files\Exchange DkimSigner\keys" /remove:g "*S-1-5-20"`. Restart, send as run F-06. Then give it back: `icacls "C:\Program Files\Exchange DkimSigner\keys" /grant "*S-1-5-20:(OI)(CI)RX"` | An error about the private key, `--expect unsigned` passes, and the service keeps running |

## 10. Address rewriting (optional)

Run this only if you use address rewriting in production. Microsoft states that DKIM signing [isn't supported](https://learn.microsoft.com/exchange/architecture/edge-transport-servers/address-rewriting) together with it, because signing normally happens first. This agent signs at a later event (`OnCategorizedMessage`) than the rewriting agent works (`OnSubmittedMessage` and `OnRoutedMessage`), so it may work.

| ID | Do | Expect |
|---|---|---|
| A-01 | `New-AddressRewriteEntry -Name "Lab" -InternalAddress old.test -ExternalAddress corp.test`, then send as run A-01 from `a@old.test` through 10.0.0.11. | **Record the result.** Good: a valid signature with `d=corp.test`. Afterwards run `Remove-AddressRewriteEntry "Lab"`. |

## 11. Upgrade and uninstall

| ID | Do | Expect |
|---|---|---|
| U-01 | Go back to the snapshot. Install the previous version, configure it as in section 6 and run S-01 as U-01a. Then install the tested version over it, offline, and run S-01 as U-01b. | Both pass with the same key file. Settings and keys are still there, and the `keys` folder has the permissions from I-04. Libraries that the new version no longer ships are gone: for an upgrade from 3.5.1, that is `System.Management.Automation.dll`. |
| U-02 | `Uninstall-DkimSigner` without `-RemoveFiles`. | `Get-TransportAgent` no longer lists the agent, the service is running, and `send` and `verify --expect unsigned` as run U-02 pass. The entry is gone from the list of installed programs. The program folder stays. |

## 12. Result

The release passes if:

* every test in sections 5, 7, 9 and 11 has the expected result,
* T-01 to T-03 have the expected result, and T-04, T-05 and A-01 are recorded,
* the transport process never ended unexpectedly,
* the Application log has no Event 1057 from `MSExchange Extensibility` for `Exchange DkimSigner`, and
* no message was lost or delivered twice.

Anything else means that the release stays a pre-release.

Copy this into the release notes or an issue:

```
Version tested:          dkim-exchange
Package SHA-256:
Exchange build:          (Get-ExchangeServer).AdminDisplayVersion
Windows Server:
.NET Framework:
Edge Subscription:       none
Date, tester:

ID     Result (pass / fail / skipped)     Remarks, AuthAs value, event log text
B-01
...
```

Keep `sent.csv`, the folder `received` and an export of the agent's events with the result:

```powershell
wevtutil epl Application C:\Temp\exchange-dkim.evtx "/q:*[System[Provider[@Name='Exchange DKIM']]]"
```

Finally, go back to the snapshot or delete the lab, including the test key. The key must never be published in DNS for a real domain.
