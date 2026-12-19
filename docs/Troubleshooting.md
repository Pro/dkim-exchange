# Reading the agent log

The Windows Forms tool used to show the agent log. The agent still writes the same entries to the Windows Application log. The source is `Exchange DKIM`. `Install-DkimSigner` creates that source if it is missing.

## Event Viewer

1. Run `eventvwr.msc`.
2. Open **Windows Logs**, then **Application**.
3. Use **Filter Current Log** and set **Event sources** to `Exchange DKIM`.

## PowerShell

```powershell
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'Exchange DKIM' } -MaxEvents 20 |
    Format-List TimeCreated, LevelDisplayName, Message
```

After a settings load, look for `Exchange DKIM settings loaded` and the domain count. Signing problems appear as errors or warnings from the same source. Debug lines are written as Information and start with `DEBUG:`.

## Log level

The default is 3: information, warnings, and errors.

```powershell
Get-DkimSignerConfig
Set-DkimSignerConfig -LogLevel 4
```

Use 4 only while debugging. Level 0 writes nothing. The agent reloads `settings.xml` without a transport restart.

If the source is missing, install did not finish or the agent could not create it. Run `Install-DkimSigner` again, send one message, and query the log again.

# Installation script problems

## Could not load file or assembly... HRESULT: 0x80131515

### Error message

```
Registering agent
Could not load file or assembly 'file:///C:\Program Files\Exchange DkimSigner\ExchangeDkimSigner.dll' or one of its
dependencies. Operation is not supported. (Exception from HRESULT: 0x80131515)
    + CategoryInfo          : InvalidArgument: (:) [Install-TransportAgent], FileLoadException
    + FullyQualifiedErrorId : [Server=EXCHANGE2013,RequestId=c4faf8ee-f91c-4548-bd1f-4ebaf6bb0e0d,TimeStamp=02/03/2014
    11:39:42] [FailureCategory=Cmdlet-FileLoadException] E9E2E55C,Microsoft.Exchange.Management.AgentTasks.InstallTra
  nsportAgent
    + PSComputerName        : exchange2013.xxx.xxx.xxx
```

### Solution

check if the .dll's are unlocked:

1. Open the folder containing the downloaded `.zip` contents.
2. Open the extracted package folder.
3. For `ExchangeDkimSigner.dll` and the other `.dll` files in this folder, make sure that they are unlocked:
4. Click Properties.
5. Go to the General tab.
6. Click Unlock file.
7. Click OK.

## Could not load file or assembly... BadImageFormatException

### Error message

```
Could not load file or assembly 'file:///C:\Program Files\Exchange DkimSigner\ExchangeDkimSigner.dll' or one of its
dependencies. This assembly is built by a runtime newer than the currently loaded runtime and cannot be loaded.
    + CategoryInfo          : InvalidArgument: (:) [Install-TransportAgent], BadImageFormatException
    + FullyQualifiedErrorId : 9AA5EBB5,Microsoft.Exchange.Management.AgentTasks.InstallTransportAgent
```

### Solution

Version 3.5.x requires .NET Framework 4.8 and Exchange Server SE. Install a current 3.5.x package. Do not retarget the project to .NET 3.5 or 4.0.

## The process cannot access the file ...

### Error message

```
copy-item : The process cannot access the file 'C:\Program Files\Exchange DkimSigner\ExchangeDkimSigner.dll' because it is
being used by another process.
```

### Solution

1. Open Powershell
2. Execute `net stop W3SVC`
3. Delete the file `C:\Program Files\Exchange DkimSigner\ExchangeDkimSigner.dll`
4. Execute `net start W3SVC`
5. Run `Install-DkimSigner` again

## The module was expected to contain an assembly manifest

### Error message

```
Registering agent:
Could not load file or assembly '...' or one of its dependencies. The module was expected to contain an assembly manifest
```

### Solution

The .dll may be corrupted. Possible cause: you are using a FTP Client to put the .dll on the server.

You need to directly download the .zip from github to the server or transfer the files via Windows Share.

Another possible solution is to either restart your server or restart the `WWW Publishing Service`:
```
net stop W3SVC
net start W3SVC
```