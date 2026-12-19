# Changelog: Exchange DKIM Signer 3.4.0 to 3.5.0.0

This note describes the source change from `dkim-exchange-original` (Exchange DKIM Signer 3.4.0, last release of [Pro/dkim-exchange](https://github.com/Pro/dkim-exchange), April 2022) to `dkim-exchange-updated` (DKIM Signing Transport Agent for Exchange Server SE 3.5.0.0).

Apply it with `apply-updated-changes.ps1`. The matching unified diff is `dkim-exchange-3.4.0-to-3.5.0.0.patch`.

Build output is not part of the change: `bin/`, `obj/`, `dist/`, `testresults/`, and `.vs/` stay out of the patch. After the patch is applied, `.\build\build.ps1` rebuilds those files.

Copyright stays with the contributors of the dkim-exchange project (`Copyright © Contributors of the dkim-exchange Project 2021-2026`). The PowerShell module lists `Author = 'dkim-exchange'`.

## Summary

3.4.0 was a Windows Forms installer and configuration tool plus an Exchange routing agent. It supported Exchange 2013 CU23, 2016 CU13, and 2019, targeted .NET Framework 4.8, used MimeKit 4.3.0, and checked [Pro/dkim-exchange](https://github.com/Pro/dkim-exchange) for updates.

3.5.0.0 is a continuation aimed at Exchange Server Subscription Edition (SE). The Windows Forms tool is gone. Operators install and configure the agent with the `DkimSigner` PowerShell module. The release is one zip, `dkim-exchange-<version>.zip`, containing that module, `ExchangeDkimSigner.dll`, `DkimSigner.Cli.dll`, one HTML documentation file, and a CycloneDX SBOM. The agent, the configuration library, and the module share version 3.5.0.0.

The signing path is still MimeKit inside `MSExchangeTransport`. The 3.5 line adds safer settings reload, sender-trust checks, key-folder permissions, package hash checks, tests, and a local `docs/` tree.

## Product, support, and packaging

* The product name in the README, assembly title, and docs is **DKIM Signing Transport Agent for Exchange Server SE**.
* 3.5.x supports Exchange Server SE RTM (15.2.2562.17) and later, including SE CU1. Exchange 2019, 2016 CU13+, and 2013 CU23+ stay on 3.4.0. Older Exchange stays on 3.3.4.
* The runtime requirement is .NET Framework 4.8 or later, on Windows Server 2019, 2022, or 2025.
* Server Core is usable: install and configuration no longer need the GUI.
* Releases are published on [ehlo-pl/dkim-exchange-transportagent](https://github.com/ehlo-pl/dkim-exchange-transportagent/releases). The 3.4.0 configuration tool still checks the original repository, so it will not offer 3.5.x.
* The only release package is `dkim-exchange-<version>.zip`. `SHA256SUMS.txt` lists `{hash}  {filename}` with two spaces.
* The zip contains one `DkimSigner` folder: `DkimSigner.psd1`, `DkimSigner.psm1`, `ExchangeDkimSigner.dll`, `DkimSigner.Cli.dll`, dependency DLLs, `dkim-exchange-<version>.html`, and `dkim-exchange-<version>.cdx.json`.
* `install.ps1` and `uninstall.ps1` are not in the 3.5.x packages. Install with `Import-Module .\DkimSigner\DkimSigner.psd1` and `Install-DkimSigner`. Uninstall with `Uninstall-DkimSigner`.
* GitHub Actions builds the package from a version tag, checks `SHA256SUMS.txt`, attests provenance, and opens a draft prerelease.

## Repository layout

| 3.4.0 | 3.5.0.0 |
| --- | --- |
| `Src\` | `src\` |
| `Src\Configuration.DkimSigner\` (WinForms) | removed |
| — | `src\Configuration.DkimSigner.Cli\` |
| — | `src\powershell\` |
| — | `src\shared\Constants.cs` |
| `Resources\`, `Screenshots\` | removed; test keys moved to `tests\resources\` |
| Wiki on GitHub | `docs\` in the repository |
| — | `build\`, `tests\`, `.github\workflows\`, `SECURITY.md` |

`DkimSigner.sln` now builds `Exchange.DkimSigner`, `Configuration.DkimSigner.Cli`, and `DkimSigner.Tests`. The Exchange reference assemblies remain in `src\Exchange.DkimSigner\lib\Exchange 15\` and are still compile-time only.

`KeyHelper.cs`, `DkimAlgorithmKind.cs`, `DkimCanonicalizationKind.cs`, the Exchange 15 reference files, `LICENSE`, and the GitHub issue and pull-request templates are unchanged apart from the `Src` to `src` directory rename.

## Configuration: Windows Forms replaced by PowerShell

The 3.4.0 tool (`Configuration.DkimSigner.exe`) installed the agent, wrote `settings.xml`, generated keys, checked DNS, showed the event log, registered a Control Panel applet, and downloaded updates from GitHub. That project and its windows are removed:

* `MainWindow`, `InstallWindow`, `UninstallWindow`, `HeaderInputWindow`, `DownloadProgressWindow`, `ExchangeTransportServiceWindow`
* GitHub API client, shell file operations, Control Panel registration, and the GUI-only constants
* Screenshots and GUI resource images

The replacement is two pieces:

* `DkimSigner.Cli.dll` (`src\Configuration.DkimSigner.Cli\`) holds settings, keys, selector checks, DNS checks, package checks, key-folder ACLs, and config export/import. It links the shared agent sources instead of copying them: `Settings.cs`, `DomainElement.cs`, `DkimAlgorithmKind.cs`, `DkimCanonicalizationKind.cs`, `KeyHelper.cs`, and `src\shared\Constants.cs`.
* `src\powershell\DkimSigner.psm1` is a thin module over that library. Exchange service control and transport-agent cmdlets stay in PowerShell.

Exported commands:

| Command | Role |
| --- | --- |
| `Get-DkimSignerConfig` / `Set-DkimSignerConfig` | Read or write log level, algorithm, canonicalization, headers, `RequireInternalSender` |
| `Get-DkimSignerDomain` / `Set-DkimSignerDomain` / `Remove-DkimSignerDomain` | List, add, or remove a signing domain |
| `New-DkimSignerKey` | Create a PEM key |
| `Test-DkimSignerDns` | Look up `selector._domainkey.domain` and compare `p=` |
| `Export-DkimSignerConfig` / `Import-DkimSignerConfig` | Copy `settings.xml` and private keys between servers |
| `Install-DkimSigner` / `Uninstall-DkimSigner` | Install or remove the agent and module |

Every command accepts `-WhatIf`. Commands that change the server show the action and leave settings, keys, files, and the transport agent unchanged. `Remove-DkimSignerDomain` asks for confirmation (`ConfirmImpact` High) and does not delete the key file.

`Export-DkimSignerConfig` without `-Path` writes `dkim-config-{datetime}-{hostname}-{samaccountname}.zip`. The timestamp is UTC, includes seconds, and ends with `Z`. The zip contains private keys.

`Install-DkimSigner` stops `MSExchangeTransport` when needed, copies the module to `C:\Program Files\Exchange DkimSigner`, protects the `keys` folder, creates the `Exchange DKIM` event source, registers `ExchangeDkimSigner.dll`, writes the uninstall registry key, copies the module to `WindowsPowerShell\Modules\DkimSigner\<version>`, and starts transport again. Leftover Windows Forms files from an older install are removed from the program folder.

`Set-DkimSignerDomain` accepts LDH selectors, including hyphens such as `s1-2024`. Underscores remain allowed for older selectors. The agent still loads selectors already stored in `settings.xml`.

`Test-DkimSignerDns` uses DnsClient 1.8.0, reads every TXT record, and can load a long DKIM key. By default it queries Windows DNS. `-ExchangeDns` prefers Exchange `ExternalDNSServers`, then `InternalDNSServers`.

The 3.4.0 online update check is gone. Operators download the zip from the Releases page.

## Transport agent

`ExchangeDkimSigner.dll` is still the routing agent. The factory class name and the install folder name `Exchange DkimSigner` are unchanged, so an existing registration still matches.

### Signing behaviour that stayed

* Signing still runs on `OnCategorizedMessage`, after content conversion.
* System messages and TNEF mail are still skipped.
* The signing domain still comes from the envelope sender (`MailItem.FromAddress`), then `Message.Sender` if the envelope address is empty.
* Domain matching is still exact and case-insensitive. A key for `example.com` does not sign `sub.example.com`.
* The `From` header is still always included in the signature.
* If signing fails, the message is still delivered unsigned and the error is logged.
* Default algorithm is still RSA-SHA256. Default canonicalization is still Simple/Simple. Docs now recommend Relaxed.

### Signing and runtime changes

* **Event 1057.** 3.4.0 stored `AgentAsyncContext` on the agent instance and called only `Complete()` in `finally`. 3.5.0.0 keeps the context local to the message, calls `Resume()` on the worker thread immediately before `Complete()`, and no longer logs Event 1057 for each signed message.
* **Settings reload.** `UpdateSettings` builds a new domain map and replaces the live map as a whole. A missing or unreadable key still skips that domain. If domains were configured and no key loads, the reload throws and the factory keeps the previous settings.
* **Failed settings load.** The factory retries a locked or partly written `settings.xml` five times, then logs and keeps the previous settings. Load and watcher failures do not throw out of the factory.
* **Atomic settings write.** `Settings.Save` writes a temp file and replaces `settings.xml` with `File.Replace`, so the agent does not read a half-written file. `Load` opens the file with `FileShare.Delete` so a replace can proceed while the agent is reading.
* **`RequireInternalSender`.** New setting, default `false`, so printers and applications on anonymous relays stay signed after upgrade. `SenderTrust` reads `X-MS-Exchange-Organization-AuthAs`. A missing header or more than one value is not treated as internal. When the sender is not internal, the agent logs a warning at most once per hour and domain (`EventThrottle`). With the setting on, that mail goes out unsigned.
* **Duplicate domains.** A second `settings.xml` entry for the same domain is ignored; the first entry is kept.
* **Weak algorithms and keys.** RSA-SHA1 logs a warning that many recipients treat such mail as unsigned. A key under 2048 bits logs a warning with the actual size.
* **Header names.** Hyphens are stripped before matching `HeaderId`, so `Message-ID` and `MessageId` both work.
* **S/MIME and PGP/MIME.** The signer calls `CryptographyModule.Initialize()` at startup. Message load uses `MimeContentStorage.Source`.
* **Logging.** Event log writes never throw. Messages longer than 30,000 characters are truncated. A failed write goes to `Trace`. Product strings come from `src\shared\Constants.cs`.
* **Domain map lookup.** `GetDomains()` returns the current map under the settings lock. `DomainElementSigner` now holds only the MimeKit signer.

`DomainElement.PrivateKeyPathAbsolute` uses `Constants.DkimSignerKeysFolder` instead of a hard-coded `keys\` prefix.

## Dependencies

| Package | 3.4.0 | 3.5.0.0 |
| --- | --- | --- |
| MimeKit | 4.3.0 | 5.1.1 |
| BouncyCastle.Cryptography | (via MimeKit) | 2.7.0, referenced directly |
| DnsClient | — | 1.8.0, configuration library only |

Production projects set `Deterministic` to true. The agent project no longer references `Microsoft.CSharp`.

## Security and install hardening

* `Install-DkimSigner` limits `C:\Program Files\Exchange DkimSigner\keys` to Administrators, SYSTEM, and Network Service. A folder whose ACL was already set by an administrator is left alone.
* A local zip install checks `SHA256SUMS.txt` when that file sits next to the package. Extraction rejects archive paths outside the extract root.
* Older flat 3.5.x packages and packages with `Src\*\bin\Release` are still accepted by the package checker.
* `SECURITY.md` states that 3.5.x is the supported line and points vulnerability reports at GitHub private advisories for `ehlo-pl/dkim-exchange-transportagent`.

## Build, tests, and CI

3.4.0 had no test project, no build script, and no GitHub Actions workflows.

3.5.0.0 adds:

* `build\build.ps1` — restore, build, MSTest, Pester, and Release packaging. Used locally and in CI.
* `build\package.ps1` — stages the `DkimSigner` module, checks required files and matching assembly versions, writes the zip and `SHA256SUMS.txt`.
* `build\docs.ps1` — builds the single HTML documentation file included in the zip. Code review notes, the changelog, and test pages are left out of that file.
* `build\sbom.ps1` — writes CycloneDX 1.5 JSON for the staged module.
* `tests\DkimSigner.Tests\` — MSTest on .NET Framework 4.8, C# 7.3. Coverage includes settings reload, sender trust, key parsing, DKIM sign/verify, selector names, key-folder ACLs, package layout, CLI behaviour, DNS checks, and `-WhatIf`.
* `tests\DkimSigner.Commands.Tests.ps1` and `tests\Invoke-DkimSignerPester.ps1` — Pester 5 tests for the exported commands.
* `tests\resources\private.pem` and `private.der` — test-only keys, moved from `Resources\Tests\`. The unused `private.xml` test key is gone.
* `tests\Integration\dkimlab.py` and `docs\Integration-Test-Edge.md` — Edge Transport lab scenario.
* `.github\workflows\ci.yml` — Debug and Release builds on `windows-latest`, test artifacts, and the Release zip.
* `.github\workflows\release.yml` — tag-driven draft prerelease with hash check and build provenance.
* `.github\dependabot.yml` — monthly updates for GitHub Actions and NuGet.

`.gitignore` now ignores `dist/` and `dkim-config-*.zip`, and uses lowercase `testresults`.

## Documentation

The GitHub wiki pages are in `docs/`: Home, Requirements, Supported versions, Installation, Uninstalling, Updating/Upgrading, Configuration, Troubleshooting, Contributing, and Changelog. New pages:

* `docs\tranport-agent-internals.md` — what the agent does, message-loss risk, and a walkthrough of the signing code. The filename keeps the original spelling.
* `docs\Integration-Test-Edge.md` — lab install and mail-flow checks.
* `docs\code-review\` — 18 December 2026 review findings and follow-up status.
* `docs\Test-scenario-coverage.md` — which operator scenarios the docs cover, using `example.com` and `example.org`.
* `SECURITY.md` at the repository root.
* `AGENTS.md` — build commands, product invariants, and coding conventions for this tree.

`docs\Troubleshooting.md` explains how to read the `Exchange DKIM` Application log in Event Viewer and PowerShell, and how to change `LogLevel`. Unlocking a downloaded zip is described in text; the Screenshots folder is gone.

`docs\Changelog.md` keeps the historical 3.4.0 and earlier table and records 3.5.0, 3.5.1, 3.5.2, and the unreleased 3.5.0.0 notes.

`README.md` describes the SE fork, the PowerShell install path, and `.\build\build.ps1`.

## Version line

| Date | Version | Change |
| --- | --- | --- |
| 18.12.2026 | 3.5.0.0 | Current tree in this patch. PowerShell module package, WhatIf, config export/import, Pester, SBOM, Event 1057 fix, DnsClient checks, hyphenated selectors, local zip hash check. |
| 18.12.2026 | 3.5.0.-1 | SHA-256 check of downloads, restricted `keys` folder, optional internal-sender signing, warnings for RSA-SHA1 and keys under 2048 bits, settings reload and event-log failures no longer stop transport, GitHub Actions packages with attestations. |
| 18.12.2026 | 3.5.0.-2 | MimeKit 5.1.1 with S/MIME and PGP/MIME support at startup. Integrated zip. One build script for local builds and CI. |
| 18.12.2026 | 3.5.0.-3 | First release of this fork. Exchange Server SE RTM and .NET Framework 4.8. MimeKit 4.18.2 and BouncyCastle 2.7.0. |
| 04.2022 | 3.4.0 | Last release of Pro/dkim-exchange. Baseline of `dkim-exchange-original`. |

## File inventory

Counts below are source files only. Build output is omitted.

### Removed from 3.4.0

Windows Forms configuration tool and GUI assets:

* `Src\Configuration.DkimSigner\` (project file, windows, GitHub client, Exchange helpers, Control Panel and uninstall registry helpers, `App.config`, `app.manifest`, `COPYING.LESSER`)
* `Resources\check.png`, `Resources\error.png`, `Resources\Mimetypes-document-seal-icon.png`, `Resources\Saki-NuoveXT-2-Mimetypes-document-seal.icns`, `Resources\Saki-NuoveXT-2-Mimetypes-document-seal.ico`
* `Resources\Tests\private.xml`
* `Screenshots\About.png`, `DebugHelper.png`, `DKIMSettings.png`, `DomainSettings.png`, `EventLogViewer.png`, `Information.png`

`Resources\Tests\private.pem` and `private.der` moved to `tests\resources\`.

### Added in 3.5.0.0

* `.github\dependabot.yml`, `.github\workflows\ci.yml`, `.github\workflows\release.yml`
* `AGENTS.md`, `SECURITY.md`
* `build\build.ps1`, `build\docs.ps1`, `build\package.ps1`, `build\sbom.ps1`
* `docs\` (wiki pages, internals, integration test, code review, scenario coverage)
* `src\Configuration.DkimSigner.Cli\` (`CliApp.cs`, `CliArguments.cs`, `ConfigPackage.cs`, `SelectorName.cs`, `FileIO\DkimDnsCheck.cs`, `FileIO\KeyFolder.cs`, `FileIO\ReleasePackage.cs`, project and assembly info)
* `src\Exchange.DkimSigner\Helper\EventThrottle.cs`, `src\Exchange.DkimSigner\Helper\SenderTrust.cs`
* `src\powershell\DkimSigner.psd1`, `src\powershell\DkimSigner.psm1`
* `src\shared\Constants.cs`
* `tests\` (MSTest project, Pester scripts, integration lab script, test keys)

### Modified

* `.gitignore`, `DkimSigner.sln`, `README.md`
* `src\Exchange.DkimSigner\DkimSigner.cs`
* `src\Exchange.DkimSigner\DkimSigningRoutingAgent.cs`
* `src\Exchange.DkimSigner\DkimSigningRoutingAgentFactory.cs`
* `src\Exchange.DkimSigner\Logger.cs`
* `src\Exchange.DkimSigner\Exchange.DkimSigner.csproj`
* `src\Exchange.DkimSigner\Properties\AssemblyInfo.cs` (title, copyright years, version 3.5.0.0)
* `src\Exchange.DkimSigner\Configuration\Settings.cs`
* `src\Exchange.DkimSigner\Configuration\DomainElement.cs`
* `src\Exchange.DkimSigner\Configuration\DomainElementSigner.cs`

The agent sources above also move from `Src\` to `src\`.

### Unchanged content

* `LICENSE`
* `.github\ISSUE_TEMPLATE.md`, `.github\PULL_REQUEST_TEMPLATE.md`
* `src\Exchange.DkimSigner\Helper\KeyHelper.cs`
* `src\Exchange.DkimSigner\Configuration\DkimAlgorithmKind.cs`
* `src\Exchange.DkimSigner\Configuration\DkimCanonicalizationKind.cs`
* `src\Exchange.DkimSigner\lib\Exchange 15\` (Exchange reference assemblies and XML docs)

