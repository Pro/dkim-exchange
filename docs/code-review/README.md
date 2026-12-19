# Code review

Whole-application review of Exchange DKIM Signer on branch `b3.5.3.1`, dated 18 December 2026. The review covered the Exchange routing agent, the configuration tool, shared settings and key helpers, the installer and updater, tests, build scripts, CI, and docs. Exchange integration, live mail flow, and the MSTest suite were not run during the original review.

The product is a routing agent inside `MSExchangeTransport` that signs outbound MIME with MimeKit, plus an elevated WinForms tool that installs the agent, writes `settings.xml`, generates PEM keys, and checks GitHub for updates. The agent runs as Network Service. The configuration tool requires administrator rights. The target is .NET Framework 4.8 and Exchange Server SE.

## Contents

* [Findings](Findings.md) — each finding, the suggested fix, and the follow-up status
* [Follow-up status](#follow-up-status) — what has been addressed on this branch

## Findings by severity

| Severity | Count |
| -------- | ----: |
| High | 3 |
| Medium | 9 |
| Low | 10 |
| Total | 22 |

## Follow-up status

Follow-up work on this branch includes the DNS Check change. The last full build passed 112 tests and produced `dist\dkim-exchange-3.5.3.3.zip`.

### Closed

| ID | Disposition |
| -- | ----------- |
| H1 | Accepted as design. `RequireInternalSender` still defaults to false so anonymous relays keep signing. Documented in [Configuration](../Configuration.md). |
| H2 | Fixed. A reload that cannot load any configured key throws, and the factory keeps the previous settings. Tests cover this. |
| H3 | Accepted as design. The signing domain comes from the envelope sender, with `Message.Sender` as fallback. Documented in configuration and Edge test docs. |
| M1 | Fixed. The GUI accepts LDH selector labels, and still allows underscores for older selectors. |
| M6 | Fixed. Local ZIP install checks `SHA256SUMS.txt` when that file is present, and extraction rejects paths outside the extract root. |
| M9 | Fixed. `SECURITY.md`, changelog, supported versions, and configuration docs now describe 3.5.x and Exchange SE. |
| L9 | Fixed. Both assemblies are 3.5.3, copyright is 2021-2026, production builds are deterministic, and the manifest comment covers current Windows and Server versions. |
| L10 | Fixed. DNS Check uses DnsClient, scans every TXT record, and can read a long DKIM key. |

### Partly closed

| ID | Status |
| -- | ------ |
| M8 | The all-keys-missing reload is now tested. There are still no tests for `DkimSigner.SignMessage` or the routing agent. |
| L1 | Docs now recommend Relaxed. New settings still default to Simple/Simple. |
| L3 | Exact domain matching is now documented in [Configuration](../Configuration.md). No parent-domain option was added. |

### Still open

| ID | Remaining issue |
| -- | --------------- |
| M2 | Signing still holds `settingsMutex` and buffers the whole message. |
| M3 | `Settings.Load` can still leave `HeadersToSign` or `Domains` null. |
| M4 | The settings watcher still has no `Error` handler, still sleeps on the watcher thread, and is never disposed. |
| M5 | Relative key paths can still contain `..`, and absolute paths are still used as-is. |
| M7 | Transport start/stop can still race, and `Dispose` can still block the UI. |
| L2 | `Logger` EventLog init and `LogLevel` are still unsynchronized. |
| L4 | The header picker still suggests MimeKit names without hyphens. |
| L5 | Domain delete can still follow a relative key path outside `keys`. |
| L6 | GitHub release listing still uses only the first API page. |
| L7 | `--install` still exits silently when the agent is already installed. |
| L8 | Generated keys can still exist briefly outside the protected keys folder. |

## What already holds up

* Signing failures are caught, logged, and the async agent context is completed in `finally`, so a bad message should not stall Exchange.
* Settings are written through a temp file and `File.Replace`, and a broken XML reload keeps the previous in-memory settings.
* Sender trust reads `X-MS-Exchange-Organization-AuthAs`, rejects missing or conflicting values, and throttles warnings.
* S/MIME and PGP/MIME handling initializes MimeKit cryptography and loads content with `MimeContentStorage.Source`.
* The keys folder ACL is limited to Administrators, SYSTEM, and Network Service, with tests for inherited Users access.
* GitHub updates require HTTPS on this repository, a SHA-256 digest, and a matching package name before the elevated installer runs.
* Release builds attest package provenance, and CI builds Debug and Release with the same script.
* Shared configuration and key code is linked into the configuration tool instead of being copied.

## Area notes

**Exchange agent.** Factory load, watcher, and logger paths are written so a settings error does not take down transport. Domain maps are replaced as a whole. `From` is always added to the signed header list. RSA-SHA1 and keys under 2048 bits are logged as warnings. Pinned MimeKit 5.1.1 and BouncyCastle.Cryptography 2.7.0 match the current patched releases for those packages.

**Configuration tool.** Install stops transport, copies Release outputs, registers the agent, and starts transport again even after a later failure. The website link is copied to the clipboard so an elevated process does not launch a browser. `MainWindow.cs` is about 1,300 lines and mixes UI, DNS, key generation, and event-log reading. That is the main maintainability hotspot.

**Tests and CI.** MSTest coverage is focused and useful: broken settings, duplicate domains, AuthAs parsing, key parsing, key-folder ACLs, ZIP layout, and GitHub package selection. Gaps are the live signing path and the routing agent itself. CI pins Actions by commit and builds both configurations.

**Docs and release.** Configuration.md explains `RequireInternalSender` and key ACLs clearly. The release workflow builds from a tag, checks `SHA256SUMS`, and creates a draft prerelease. Public docs were updated after the review for 3.5.x, Exchange SE, and the security policy.

## Original suggested order of work

| Order | Change | Why first |
| ----- | ------ | --------- |
| 1 | Keep previous domains when a reload cannot load any key | A settings save or file lock can currently stop all signing |
| 2 | Sign from the From header domain | Wrong or missing signatures, and DMARC alignment failures |
| 3 | Default `RequireInternalSender` to true on new installs | Stops the agent from signing spoofed mail that Exchange relays |
| 4 | Allow hyphenated selectors and null-safe settings lists | Common operator configs fail in the GUI or on reload |
| 5 | Add SignMessage and routing-agent tests | The current suite does not lock the live signing path |

Items 2 and 3 were later accepted as intended design and documented. Item 1 is fixed. Item 4 is half done: hyphenated selectors work, null-safe settings lists are still open. Item 5 is partly done.

## Suggested follow-up

**Add a root `.editorconfig`.** The repo has no `.editorconfig` or formatter. Agents and editors currently have to copy style from nearby files. A small checked-in file would lock the conventions already used in the C# sources:

* tabs for indentation
* CRLF line endings
* UTF-8
* trim trailing whitespace, except where Markdown needs it
* final newline

Do not add a generic formatter in the same change. A default C# formatter would fight the existing Allman braces and tab indentation. Keep `AGENTS.md` as the style rule until an `.editorconfig` exists, and do not reformat the tree just to introduce one.
