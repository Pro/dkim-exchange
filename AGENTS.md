# AGENTS.md

This file is the coding source of truth for agents. Operator docs live in `docs/`. Human contributor notes in `docs/Contributing.md` are older and still mention the original Pro repository.

## Repository overview

This repository contains a Microsoft Exchange transport agent. The release is distributed as the `DkimSigner` PowerShell module. The agent and the configuration library stay DLL files.

- `src/Exchange.DkimSigner/` - Exchange routing agent, DKIM signing implementation, settings, logging, and key helpers.
- `src/shared/` - sources compiled into both the agent and the configuration library.
- `src/Exchange.DkimSigner/lib/Exchange 15/` - Exchange reference assemblies. They are compile-time only (`Private=False`) and are not shipped in the package.
- `src/Configuration.DkimSigner.Cli/` - .NET Framework library that reuses settings, keys, package checks, and DNS checks without WinForms.
- `src/powershell/` - `DkimSigner` module sources. The release zip contains one `DkimSigner` folder with this module, `ExchangeDkimSigner.dll`, and `DkimSigner.Cli.dll`.
- `tests/DkimSigner.Tests/` - MSTest suite targeting .NET Framework 4.8.
- `tests/resources/` - test-only key files copied into the test output.
- `build/` - PowerShell build and package scripts.
- `docs/` - project documentation, including `docs/code-review/` for the 18 December 2026 review and its follow-up status.
- `.github/workflows/` - CI and tag-driven release.
- `SECURITY.md` - supported versions and private vulnerability reporting.
- `AI.md` - AI use is allowed; a human must still control and test the change.
- `DkimSigner.sln` - Visual Studio solution.

The CLI library links selected source files from `src/Exchange.DkimSigner/` rather than duplicating implementations. Do not create a second copy when changing shared configuration, domain, or key code.

The Git remote is `ehlo-pl/dkim-exchange-transportagent`. Product constants, package names, and the configuration tool still use `dkim-exchange`.

## Environment and build commands

- Builds require Windows, Visual Studio 2022 or MSBuild Build Tools, the .NET Framework 4.8 targeting pack, the .NET SDK for tests, and Pester 5 or later for the PowerShell command tests.
- Use PowerShell, not a POSIX shell, for repository build scripts.
- After a code, test, or project-file change, build and test Debug:

 ```powershell
 .\build\build.ps1 -Configuration Debug
 ```

- Full build, test, and Release packaging:

 ```powershell
 .\build\build.ps1
 ```

- Build and test Release without treating packaging as optional:

 ```powershell
 .\build\build.ps1 -Configuration Release
 ```

- Build without tests:

 ```powershell
 .\build\build.ps1 -Configuration Release -SkipTests
 ```

- Run tests only after the matching configuration is built:

 ```powershell
 dotnet test .\tests\DkimSigner.Tests\bin\Debug\DkimSigner.Tests.dll `
 --logger 'trx;LogFileName=results.trx' `
 --logger 'console;verbosity=normal' `
 --results-directory .\testresults
 ```

Use `bin\Release` in that command after a Release build. Both `Debug` and `Release` are exercised by CI. `build\build.ps1` also runs the Pester tests in `tests\DkimSigner.Commands.Tests.ps1`. Release builds create `dist/dkim-exchange-<version>.zip` and `dist/SHA256SUMS.txt`. Docs-only changes do not need a rebuild. Run the full Release script when packaging, installer layout, or release files change.

## Product invariants

Keep these unless the requested behavior explicitly changes them:

- The agent chooses the signing domain from the envelope sender (`MailItem.FromAddress`), then falls back to `Message.Sender`. The `From` header is still signed.
- Domain matching is exact and case-insensitive. A key for `example.com` does not sign `sub.example.com`.
- `RequireInternalSender` defaults to false so printers and applications on anonymous relays still get signed. The UI and docs still recommend turning the check on when every legitimate sender is marked Internal.
- The CLI library validates selector names with `SelectorName`. The agent still loads selectors already stored in `settings.xml`.
- GitHub installs require HTTPS on this repository and a SHA-256 digest. Local ZIP install stays available. When `SHA256SUMS.txt` sits next to the zip, the tool requires a matching hash. Extraction rejects archive paths outside the extract root.
- Preserve DKIM constants and defaults unless the requested behavior explicitly changes them.

## Change conventions

- Write C# 7.3 and target .NET Framework 4.8. Only the test project currently pins `LangVersion`. Do not introduce newer language features or APIs even if a production project still compiles them.
- Match existing formatting: tabs for indentation, braces on their own lines, CRLF line endings, and XML documentation for public types and methods.
- This repo has no `.editorconfig` or formatter. Match the surrounding file. Do not run a generic C# formatter or reformat unrelated code.
- Keep changes focused.
- Update the matching `.csproj` `Compile` entry when adding a source file. These are old-style project files.
- Keep private key material, test keys, and release credentials out of source changes and logs. The repository test key in `tests/resources/private.pem` is test-only.
- Do not rename or move package files expected by `build/package.ps1` or the configuration installer.
- Do not bump MimeKit, BouncyCastle, or other package versions unless the task asks for it.
- After a behavior, install, or support change, update the matching `docs/` page and the unreleased notes in `docs/Changelog.md`.
- Do not edit generated output under `bin/`, `obj/`, `dist/`, or `testresults/`.
- Do not commit, tag, or push unless asked.

### Shared code

Both the agent and the CLI library compile `src/shared/Constants.cs`. Product names and default paths used by those libraries and by the PowerShell module belong there.

The CLI library also links these exchange-project sources:

- `Configuration/DkimAlgorithmKind.cs`
- `Configuration/DkimCanonicalizationKind.cs`
- `Configuration/DomainElement.cs`
- `Configuration/Settings.cs`
- `Helper/KeyHelper.cs`

When changing one of these files, verify both the Exchange agent and CLI library build. Avoid assembly alias conflicts in tests; the test project exposes the CLI library as `dkimcli`.

### Exchange runtime safety

- Signing runs in Exchange transport process threads. User-facing settings reload and signing failures must not crash the process.
- Do not throw from settings watcher callbacks, background thread handlers, or event-log paths.
- Preserve atomic settings replacement and keep the existing settings active when a reload is invalid or incomplete.
- A reload that cannot load any configured domain key must keep the previous settings.
- Preserve `AgentAsyncContext.Complete()` behavior and complete asynchronous contexts in `finally`. Call `Resume()` on the worker thread immediately before `Complete()`.
- Keep message formatting changes in mind: DKIM signatures can be invalidated by MIME reformatting.
- S/MIME and PGP/MIME handling relies on MimeKit cryptography initialization and `MimeContentStorage.Source`; do not remove or bypass these protections.

### Installer and package contract

- The release package is `dkim-exchange-<version>.zip`. It contains one folder, `DkimSigner`, which is the PowerShell module. That folder holds `DkimSigner.psd1`, `DkimSigner.psm1`, `ExchangeDkimSigner.dll`, `DkimSigner.Cli.dll`, and their dependencies. The Windows Forms tool is not copied into that folder. The documentation is one HTML file, `dkim-exchange-<version>.html`, in that folder. The same folder also contains the CycloneDX SBOM `dkim-exchange-<version>.cdx.json`, generated by `build/sbom.ps1` during packaging. Older flat 3.5.x packages and packages with `Src\*\bin\Release` are still accepted.
- `SHA256SUMS.txt` lists `{hash}  {filename}` with two spaces.
- `Install-DkimSigner` copies the module to `C:\Program Files\Exchange DkimSigner` and registers `ExchangeDkimSigner.dll` from that folder.

## Tests

- MSTest tests live in `tests/DkimSigner.Tests/` and use `[TestClass]`, `[TestMethod]`, and `[DataTestMethod]`/`[DataRow]` where appropriate.
- Pester tests for the exported PowerShell commands live in `tests/DkimSigner.Commands.Tests.ps1` and need Pester 5 or later. `tests/Invoke-DkimSignerPester.ps1` runs them in Windows PowerShell.
- Use `Assert.ThrowsExactly` for expected exact exception types.
- Tests that mutate shared static state or files should use `[DoNotParallelize]` and clean up in `TestInitialize`/`TestCleanup`.
- Add focused tests for behavior changes, especially settings reload safety, key parsing, DKIM verification/tampering, sender trust, selector names, package layout, and PowerShell commands.
- Test key files are copied from `tests/resources/`.
- Package tests may inspect built assemblies and `dist` files, so run the full build script when changing packaging.

## Versioning and release process

- Keep the `AssemblyVersion` in all of:
 - `src/Exchange.DkimSigner/Properties/AssemblyInfo.cs`
 - `src/Configuration.DkimSigner.Cli/Properties/AssemblyInfo.cs`
- Those assemblies must use the same version. `build/package.ps1` fails the build if the configuration library and the agent differ.
- Releases are tag-driven through `.github/workflows/release.yml`. Update both assembly versions before tagging.
- Create and push a matching tag such as `v3.5.3`; do not rename generated package files.
- Release workflow output is a draft prerelease. Publishing and removing the prerelease flag are manual follow-up steps.

## Pull requests

Follow `.github/PULL_REQUEST_TEMPLATE.md`:

- list the changes included in the PR
- reference an issue with `Fixes #` only when an issue exists

This repository currently has GitHub issues disabled. Report vulnerabilities through the private advisory link in `SECURITY.md`.
