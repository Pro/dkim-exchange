# Uninstalling the Transport Agent

In an elevated Exchange Management Shell:

```powershell
Import-Module DkimSigner
Uninstall-DkimSigner -RemoveFiles
```

Without `-RemoveFiles`, the agent is unregistered and the program folder stays, including `keys`.

`Uninstall-DkimSigner -WhatIf` shows the uninstall and does not change the agent, the service, or the files.

`Programs and Features` runs the same uninstall. Keys under `C:\Program Files\Exchange DkimSigner\keys` are removed when the program folder is removed.

For 3.4.0 and earlier, use that release and the [original wiki](https://github.com/Pro/dkim-exchange/wiki/Uninstalling).
