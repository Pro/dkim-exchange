# Findings

Each finding keeps the original review text. The status line records the follow-up on branch `b3.5.3.1` after 18 December 2026. See [the review index](README.md) for the current summary.

## High

### H1. Default settings sign mail that Exchange does not mark as internal

* **Area:** Signing
* **Where:** `Settings.cs`, `DkimSigner.MaySign`, `docs/Configuration.md`
* **Status:** Accepted as design. Documented.

`RequireInternalSender` defaults to false. The agent then signs any message whose envelope sender domain is configured, including spoofed mail that Exchange accepted and later relays. The docs and UI already recommend turning the check on, but a fresh install still signs untrusted senders.

**Suggested fix.** Default `RequireInternalSender` to true for new installs, keep false only when loading older `settings.xml` files, and keep the relay warning path.

**Follow-up.** The default stays false so printers and applications on anonymous relays still get signed. [Configuration](../Configuration.md) now describes that intent.

### H2. A settings reload can drop every domain when keys fail to load

* **Area:** Settings
* **Where:** `DkimSigner.UpdateSettings`
* **Status:** Fixed.

Missing or unreadable key files are skipped. If every domain is skipped, `UpdateSettings` still replaces the live domain map with an empty dictionary. Signing then stops until a later successful reload. The factory only keeps previous settings when `Load` or `UpdateSettings` throws.

**Suggested fix.** If the new map is empty while domains were configured, keep the previous map and log an error. Treat a total key-load failure as a failed reload.

**Follow-up.** `UpdateSettings` now throws when configured domains exist and no key loads. The factory keeps the previous settings. Tests cover the agent and the factory.

### H3. Domain lookup uses the envelope sender, not the From header

* **Area:** Signing
* **Where:** `DkimSigningRoutingAgent.SignMailItem`
* **Status:** Accepted as design. Documented.

The agent chooses the signing domain from `MailItem.FromAddress`, then falls back to `Message.Sender`. DKIM and DMARC alignment depend on the RFC 5322 From header. When envelope and header domains differ, the message can be left unsigned, signed with the wrong key, or signed with a `d=` value that does not align with From.

**Suggested fix.** Resolve the signing domain from the From header, keep the envelope only as a fallback for empty From, and skip signing when From is missing or multi-valued.

**Follow-up.** Envelope-sender lookup is the intended design. [Configuration](../Configuration.md) and the [Edge integration test](../Integration-Test-Edge.md) now describe it.

## Medium

### M1. Selector validation rejects hyphens

* **Area:** Config UI
* **Where:** `MainWindow.txtDomainSelector_TextChanged`
* **Status:** Fixed.

The GUI regex allows only letters, digits, underscores, and one optional extra label. DKIM selectors are DNS labels, so common values such as `s1-2024` cannot be saved from the UI even though the agent would accept them from `settings.xml`.

**Suggested fix.** Allow LDH labels: letters, digits, and hyphens, 1 to 63 characters per label.

**Follow-up.** `SelectorName` accepts LDH labels. Underscores remain allowed for older selectors. Tests cover the accepted and rejected forms.

### M2. Every signature holds the settings lock and buffers the whole message

* **Area:** Signing
* **Where:** `DkimSigner.SignMessage`
* **Status:** Open.

`SignMessage` copies the MIME stream to memory twice and holds `settingsMutex` during RSA signing. Concurrent messages serialize on that lock. Large attachments raise memory use inside the Exchange transport process. There is also no size cap before `MimeMessage.Load`.

**Suggested fix.** Snapshot the signer and header list under the lock, sign outside it, and consider a size limit or streaming path for large messages.

### M3. Deserialized settings can leave HeadersToSign or Domains null

* **Area:** Settings
* **Where:** `Settings.Load`, `DkimSigner.UpdateSettings`, `MainWindow.LoadDkimSignerConfig`
* **Status:** Open.

`Load` copies `HeadersToSign` and `Domains` from XML with no null fallback. A hand-edited file that omits or nils those lists can throw during reload or when the configuration window opens. The agent catches reload exceptions; the GUI `foreach` does not.

**Suggested fix.** After deserialize, replace null lists with empty lists, and reject a settings object that cannot be applied.

### M4. Settings watcher can miss or delay reloads

* **Area:** Settings
* **Where:** `DkimSigningRoutingAgentFactory.WatchSettings`, `TryLoadSettings`
* **Status:** Open.

The watcher has no `Error` handler, so a buffer overflow can silently stop notifications. `TryLoadSettings` sleeps on the watcher thread. `Load` returning false is not retried, unlike exceptions. The watcher is never disposed with the factory.

**Suggested fix.** Handle `Watcher.Error` by recreating the watcher, retry when the file is briefly missing, and avoid sleeping on the event thread.

### M5. Private key paths are not confined to the keys folder

* **Area:** Signing
* **Where:** `DomainElement.PrivateKeyPathAbsolute`
* **Status:** Open.

A relative `PrivateKeyFile` is combined with `keys\` and may contain `..`. An absolute path is used as-is. Anyone who can write `settings.xml` can point the Network Service agent at another readable PEM file. `settings.xml` lives under Program Files, so this is defense in depth.

**Suggested fix.** Resolve the full path and require it to stay under the keys directory unless an administrator set an absolute path that already has restricted ACLs.

### M6. Local ZIP install skips the hash check used for GitHub downloads

* **Area:** Installer
* **Where:** `InstallWindow.btInstall_Click`, `ReleasePackage.Extract`
* **Status:** Fixed.

GitHub packages are accepted only with an HTTPS URL on this repository and a SHA-256 digest. A ZIP chosen from disk is extracted and installed elevated with no hash check. Extract relies on `ZipFile.ExtractToDirectory` and does not add its own zip-slip path check.

**Suggested fix.** Keep local install, but require a matching `SHA256SUMS` entry when one is present, and reject archive entries that resolve outside the extract root.

**Follow-up.** Local install still works. When `SHA256SUMS.txt` sits next to the zip, the tool requires a matching hash. Extraction rejects archive entries that resolve outside the extract root. Tests cover both checks.

### M7. Transport service control is racy and can freeze the UI

* **Area:** Installer
* **Where:** `TransportService.Do`, `Dispose`, `UninstallWindow`, `ExchangeTransportServiceWindow`
* **Status:** Open.

`Do` starts a worker when `thread` is null or Stopped, which can race. `Dispose` joins that worker on the UI thread, so a slow stop or start freezes the window for up to five minutes. Uninstall and agent enable/disable call `Dispose` immediately after `Do`.

**Suggested fix.** Serialize start/stop on one worker, wait asynchronously, and keep the UI responsive with a timeout message.

### M8. Signing tests never run DkimSigner.SignMessage or the routing agent

* **Area:** Tests
* **Where:** `tests/DkimSigner.Tests/DkimSigningTests.cs`
* **Status:** Partly closed.

The suite verifies MimeKit signing, S/MIME body preservation, settings reload, sender trust, keys, and packages. It does not cover envelope versus From-header domain choice, `SignMessage` rewrite, TNEF skip, or a failed all-keys reload.

**Suggested fix.** Add tests around `SignMessage` and the domain decision, including a reload that cannot read any key.

**Follow-up.** Tests now cover a reload that cannot read any key. There are still no tests for `SignMessage` or the routing agent.

### M9. SECURITY.md and several docs still describe the old project

* **Area:** Docs
* **Where:** `SECURITY.md`, `docs/Changelog.md`, `docs/Supported-Versions.md`, `docs/Configuration.md`
* **Status:** Fixed.

`SECURITY.md` is the GitHub template with versions 4.x and 5.x. The changelog stops at 3.3.4. Supported versions still list Exchange 2007 through 2019. Configuration.md misspells `settings.xml` as `settigs.xml` and still recommends Simple canonicalization.

**Suggested fix.** Publish a real security contact, document 3.5.x and Exchange SE, and align canonicalization guidance with current practice.

**Follow-up.** The security policy, changelog, supported versions, and configuration docs now describe 3.5.x, Exchange SE, and Relaxed canonicalization.

## Low

### L1. Default canonicalization is Simple/Simple

* **Area:** Signing
* **Where:** `Settings` constructor, `docs/Configuration.md`
* **Status:** Partly closed.

Simple canonicalization breaks more easily when a later hop rewrites whitespace. Relaxed/Relaxed is the usual choice for mail that leaves Exchange.

**Suggested fix.** Default new settings to Relaxed for header and body, and document why.

**Follow-up.** Docs now recommend Relaxed. New settings still default to Simple/Simple.

### L2. Logger and LogLevel are not synchronized

* **Area:** Signing
* **Where:** `Logger.cs`
* **Status:** Open.

The EventLog instance is created without a lock, and `LogLevel` is a plain int. Logging already swallows exceptions, so this is unlikely to crash transport, but concurrent first writes can race.

**Suggested fix.** Initialize the EventLog once under a lock, and read `LogLevel` in a thread-safe way.

### L3. Domain matching is exact, with no subdomain fallback

* **Area:** Signing
* **Where:** `DkimSigningRoutingAgent.SignMailItem`
* **Status:** Documented.

A key for `example.com` does not sign mail from `sub.example.com`. That is safe, but operators often expect organizational-domain matching.

**Suggested fix.** Document exact matching, or add an explicit parent-domain option.

**Follow-up.** [Configuration](../Configuration.md) now states that domain matching is exact and case-insensitive. No parent-domain option was added.

### L4. Header picker suggests MimeKit enum names without hyphens

* **Area:** Config UI
* **Where:** `HeaderInputWindow`
* **Status:** Open.

Autocomplete lists names such as `MessageId`. The agent accepts `Message-ID` after stripping hyphens, so this is mostly a usability issue. Arbitrary header names can still be typed and then ignored at reload.

**Suggested fix.** Offer the RFC header names the agent actually signs, and warn when a name will be ignored.

### L5. Deleting a domain can follow a relative key path outside keys

* **Area:** Config UI
* **Where:** `MainWindow.btDomainDelete_Click`
* **Status:** Open.

The delete path is `Path.Combine(keys, txtDomainPrivateKeyFilename.Text)`. A value such as `..\settings.xml` would resolve outside the keys folder. The tool already runs elevated.

**Suggested fix.** Resolve the path and delete only files under the keys directory.

### L6. GitHub release list uses only the first API page

* **Area:** Installer
* **Where:** `GitHub/Api.cs`, `ApiWrapper.GetAllRelease`
* **Status:** Open.

The unauthenticated releases call returns at most 30 items and has no pagination. Older packages disappear from the install dropdown once the repository has more releases. Failures are swallowed and shown as a connection error.

**Suggested fix.** Follow Link pagination, and surface HTTP status when the API call fails.

### L7. --install exits silently when the agent is already installed

* **Area:** Installer
* **Where:** `Program.Main`
* **Status:** Open.

With `--install`, the window is created only when the agent is missing. If it is already installed, `oForm` stays null and the process ends with no message.

**Suggested fix.** Open `MainWindow`, or tell the user the agent is already installed.

### L8. Generated keys exist briefly before folder ACLs are applied

* **Area:** Installer
* **Where:** `MainWindow.GenerateKey`, `SetDomainKeyPath`
* **Status:** Open.

`Protect` is called before the save dialog, but a key written outside the keys folder keeps the destination folder ACL until the user agrees to move it.

**Suggested fix.** Write keys only under the protected keys folder, or apply a restrictive ACL immediately after create.

### L9. Build metadata and branch version are out of step

* **Area:** Docs
* **Where:** `AssemblyInfo.cs`, `Exchange.DkimSigner.csproj`
* **Status:** Fixed.

Both assemblies are 3.5.2 while the branch is `b3.5.3.1`. Copyright still says 2021. Production projects set `Deterministic` to false. The app manifest lists Windows Server versions only through 2019.

**Suggested fix.** Bump versions together before tagging, refresh copyright, and add current `supportedOS` GUIDs.

**Follow-up.** Both assemblies are 3.5.3. Copyright is 2021-2026. Production projects set `Deterministic` to true. The manifest comment notes that the Windows 10 GUID also covers Windows 11 and Server 2022/2025.

### L10. DNS check uses the first TXT record and an old resolver library

* **Area:** Config UI
* **Where:** `MainWindow.btDomainCheckDNS_Click`, Heijden.Dns 2.0.0
* **Status:** Fixed.

The check compares only `RecordsTXT[0]`. A domain with several TXT records can report a mismatch even when the DKIM record is present. The DNS library is old and unmaintained.

**Suggested fix.** Scan all TXT records for a DKIM `p=` value, and consider the system DNS APIs.

**Follow-up.** Check now uses DnsClient, joins the parts of each TXT record, and selects the DKIM value among all TXT answers. With System DNS checked it queries Windows DNS. Unchecked, it prefers Exchange `ExternalDNSServers`, then `InternalDNSServers`, then Windows DNS.
