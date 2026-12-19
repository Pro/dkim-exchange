# Installing the Transport Agent

The release is a PowerShell module. The Exchange agent and the configuration library stay DLL files inside that module. The Windows Forms tool is not in the module folder.

Release packages:

* `dkim-exchange-<version>.zip`: one folder, `DkimSigner`, containing `DkimSigner.psd1`, `DkimSigner.psm1`, `ExchangeDkimSigner.dll`, `DkimSigner.Cli.dll`, and their dependencies. `DkimSigner\dkim-exchange-<version>.html` is the documentation, and `DkimSigner\dkim-exchange-<version>.cdx.json` is the CycloneDX software bill of materials.
* `SHA256SUMS.txt`: SHA-256 hash of that zip.

## Install

1. Download `dkim-exchange-<version>.zip` from the [releases page](https://github.com/ehlo-pl/dkim-exchange-transportagent/releases).
2. Put `SHA256SUMS.txt` from the same release next to the zip and compare the hash:
   `Get-FileHash .\dkim-exchange-<version>.zip`
3. Remove the download mark if Windows added one:
   `Unblock-File .\dkim-exchange-<version>.zip`
4. Extract the zip.
5. In an elevated Exchange Management Shell, from the extracted folder:

```powershell
Import-Module .\DkimSigner\DkimSigner.psd1
Install-DkimSigner
```

`Install-DkimSigner` checks the package when you pass `-Path` to the zip, copies the module to `C:\Program Files\Exchange DkimSigner`, registers `ExchangeDkimSigner.dll` as the transport agent, and copies the module to `WindowsPowerShell\Modules` so later sessions can run `Import-Module DkimSigner`. `Install-DkimSigner -WhatIf` shows that action and does not stop transport or copy files.

6. Configure the agent with the module. See [Configuration](Configuration.md).
7. After the settings are saved, the agent reloads them.

After installation, check the Application event log for errors or warnings from the source `Exchange DKIM`.

DKIM Signing Transport Agent for Exchange Server SE should run after other agents that might modify headers. Give it a low priority, which is a high priority number. List the agents with `Get-TransportAgent`. Change the priority with:

`Set-TransportAgent -Identity "Exchange DkimSigner" -Priority 3`

Use the highest priority number in that list if other agents are already present.

If you must install 3.4.0 or earlier, use that release and the [original wiki](https://github.com/Pro/dkim-exchange/wiki/Installation). Those older packages used `install.ps1`.

## Problems?

See [Troubleshooting](Troubleshooting.md).
