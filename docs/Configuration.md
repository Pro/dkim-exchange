# Configuring the agent

After installing the agent, configure it with the `DkimSigner` PowerShell module. The module loads `DkimSigner.Cli.dll`. `ExchangeDkimSigner.dll` stays the transport agent. You can also edit `settings.xml` (see [Manual Configuration](#manual-configuration)).

Please Note:  
If you have configured your server to only send in the TNEF message format, your mails will not be signed.
To disable it, use the following powershell command (see also [#170](https://github.com/Pro/dkim-exchange/issues/170)).
```
Set-RemoteDomain -Identity * -TNEFEnabled $false
```

## Command line and PowerShell

Import the module in an elevated Exchange Management Shell:

```powershell
Import-Module DkimSigner
Get-DkimSignerConfig
Set-DkimSignerConfig -LogLevel 3 -RequireInternalSender $false
New-DkimSignerKey -Path example.com.pem -Bits 2048
Set-DkimSignerDomain -Domain example.com -Selector selector1 -PrivateKeyFile example.com.pem
Test-DkimSignerDns -Domain example.com -Selector selector1
Export-DkimSignerConfig
```

`DkimSigner.Cli.dll` does the settings, key, package, and DNS work. The PowerShell module loads that assembly and calls it. `Install-DkimSigner` and `Uninstall-DkimSigner` also stop and start `MSExchangeTransport` and call the Exchange transport-agent cmdlets.

Every module command accepts `-WhatIf`. Commands that change settings, keys, files, or the transport agent then show the action and leave the server unchanged. `Get-DkimSignerConfig`, `Get-DkimSignerDomain`, and `Test-DkimSignerDns` still read and report.

## Domains

After `example.com` and `example.org` are configured, list them with `Get-DkimSignerDomain`. The listing below is sample output:

```powershell
Get-DkimSignerDomain
```

```
Domain      Selector  PrivateKeyFile
------      --------  --------------
example.com selector1 example.com.pem
example.org selector1 example.org.pem
```

`Remove-DkimSignerDomain` stops signing for one domain and leaves the others in place. It asks for confirmation because `ConfirmImpact` is High. The key file is not deleted.

```powershell
Remove-DkimSignerDomain -Domain example.org
```

```
Removed example.org
```

```powershell
Get-DkimSignerDomain
```

```
Domain      Selector  PrivateKeyFile
------      --------  --------------
example.com selector1 example.com.pem
```

Use `-Confirm:$false` to skip the prompt, or `-WhatIf` to show the removal without changing `settings.xml`. Mail from `example.org` then goes out unsigned. Mail from `example.com` is still signed.

## Export and import

`Export-DkimSignerConfig` writes `settings.xml` and the private keys to a zip. Called without `-Path`, it saves `dkim-config-{datetime}-{hostname}-{samaccountname}.zip` in the current directory. The timestamp is UTC, includes seconds, and ends with `Z`. The last part is the sAMAccountName of the caller.

```powershell
Export-DkimSignerConfig
Export-DkimSignerConfig -Path C:\Temp\dkim-config.zip
```

On another server, install the agent first, then import that zip. `-LogLevel` can override the exported log level. The zip contains private keys, so treat it as a secret.

```powershell
Import-DkimSignerConfig -Path .\dkim-config-20261219-084812Z-EDGE01-admin.zip
Import-DkimSignerConfig -Path .\dkim-config.zip -LogLevel 3
```

## Manual Configuration

Open `C:\Program Files\Exchange DkimSigner\settings.xml` and configure the DKIM agent.

Here's an example file:

```xml
<?xml version="1.0" encoding="utf-8"?>
<Settings xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">
  <Loglevel>3</Loglevel>
  <SigningAlgorithm>RsaSha256</SigningAlgorithm>
  <HeaderCanonicalization>Relaxed</HeaderCanonicalization>
  <BodyCanonicalization>Relaxed</BodyCanonicalization>
  <!-- Off by default so mail from anonymous relays, such as printers and applications, is still signed. -->
  <RequireInternalSender>false</RequireInternalSender>
  <HeadersToSign>
    <string>From</string>
    <string>Subject</string>
    <string>To</string>
    <string>Date</string>
    <string>Message-ID</string>
  </HeadersToSign>
  <Domains>
    <DomainElement>
      <Domain>example.com</Domain>
      <Selector>ex201302</Selector>
	  <!-- if relative path, then it's relative to C:\Program Files\Exchange DkimSigner\keys -->
      <PrivateKeyFile>example.com\ex201302.private</PrivateKeyFile>
    </DomainElement>
    <DomainElement>
      <Domain>example.org</Domain>
      <Selector>ex201302</Selector>
	  <!-- if relative path, then it's relative to C:\Program Files\Exchange DkimSigner\keys -->
      <PrivateKeyFile>example.org\ex201302.private</PrivateKeyFile>
    </DomainElement>
  </Domains>
</Settings>
```

You can add as many domain items as you need. For each domain item, the domain, the selector and the path to the private key file is needed.

The selector is a DNS name. Each label may contain letters, digits and hyphens, and is 1 to 63 characters long. `Set-DkimSignerDomain` also still accepts underscores, which earlier versions allowed.

`Test-DkimSignerDns` looks up `selector._domainkey.domain` and compares the `p=` value with the suggested record. It reads every TXT record and joins the character-strings of a long key. By default it queries the Windows resolver. Pass `-ExchangeDns` to query Exchange `ExternalDNSServers` first, then `InternalDNSServers`. If those lists are empty or Exchange cannot be queried, the check uses Windows DNS. An empty Exchange list is normal when transport uses the DNS servers of the network adapters.

This path may be relative or absolute.

Possible values for `HeaderCanonicalization` and `BodyCanonicalization` are `Simple` and `Relaxed`. `Relaxed` is recommended, because later hops often rewrite whitespace and `Simple` signatures then fail.

### Which mail is signed

The agent chooses the signing domain from the envelope sender, which Exchange exposes as `MailItem.FromAddress`. That is the address used in the SMTP `MAIL FROM` command. Domain matching is exact and case-insensitive: a key for `example.com` does not sign mail from `sub.example.com`.

If the envelope sender is empty, as it often is for NDRs, the agent uses the domain of `Message.Sender`. If neither address yields a domain, the message is not signed.

This is intentional. The transport agent signs as the server that is sending the message, using the envelope identity Exchange is routing. The `From` header is still included in the signature, as DKIM requires. When the envelope domain and the `From` header domain differ, the signature uses `d=` of the envelope domain. DMARC alignment then depends on that `d=` value matching the `From` header domain, so keep those domains the same if you rely on DMARC.

By default, `RequireInternalSender` is `false`. The agent then signs every message whose envelope sender is in a configured domain, including mail that Exchange does not mark as internal.

That default is intentional. Many Exchange servers accept mail from printers, scanners, and applications through an [anonymous relay](https://learn.microsoft.com/exchange/mail-flow/connectors/allow-anonymous-relay) connector. Exchange marks those senders `Anonymous`, not `Internal`. Leaving the check off keeps that mail signed after an upgrade, which is the usual reason to run this agent on a server that already relays device and application mail.

The same default also means the agent cannot tell your own relayed mail from spoofed mail that arrives from the internet with a sender in your domain. Such mail can be signed too, for example when it is forwarded outside.

Set `RequireInternalSender` to `true` with `Set-DkimSignerConfig -RequireInternalSender $true` when every legitimate sender is marked `Internal`. Exchange sets `X-MS-Exchange-Organization-AuthAs` itself and removes it from mail that comes from untrusted sources. Turn the setting on only after you have checked relays:

* Printers and applications that send through an anonymous relay connector are marked `Anonymous`, so their mail is no longer signed.
* To have it signed, configure that connector as Externally Secured, and restrict it to the IP addresses of those devices.

Whichever setting you use, the agent logs a warning when the sender of a message isn't marked as internal, at most once per hour and domain. Look for these warnings before you change the setting.

If signing fails, the message is still sent, without a signature, and the error is logged. Monitor the Application event log for errors and warnings from the source `Exchange DKIM`.

If a settings reload cannot load a key for any configured domain, the agent keeps the previous settings and logs an error. A missing key for only one of several domains still skips that domain.

### Logging
DKIM Signing Transport Agent for Exchange Server SE logs by default all errors and warnings into EventLog.
You can set the LogLevel in the `settings.xml` file:

Possible values:
* 0 = no logging
* 1 = Error only
* 2 = Warn+Error
* 3 = Info+Warn+Error
* 4 = Debug+Info+Warn+Error

The debug level should only be enabled if you need to debug functionality. Otherwise it will fill up your EventLog unnecessarily. Debug messages are shown with the information icon but will begin with the keyword 'DEBUG:'

## Creating the keys

Create the private and public keys with `New-DkimSignerKey`, or create them with any other tool and point `Set-DkimSignerDomain` at the private key file.

If you have a linux installation, use (from the opendkim package):  
    `opendkim-genkey -D target_directory/ -d example.com -s sel2012`  
or openssl (on Windows I personally recommend https://kb.firedaemon.com/support/solutions/articles/4000121705-openssl-binary-distributions-for-microsoft-windows distribution):  
    `openssl genrsa -out private.pem`  

The keys have to be in PEM format.

### Who can read the keys

Anyone who can read a private key can sign mail for your domain. When it installs the agent, `Install-DkimSigner` limits access to `C:\Program Files\Exchange DkimSigner\keys` to administrators, the system and Network Service, the account that the Exchange transport service runs as.

* Permissions that you set explicitly on the folder are kept. A folder that doesn't inherit permissions isn't changed at all.
* If your transport service runs as another account, give that account read access to the folder.
* Keys stored in other folders are not protected. Set their permissions yourself.

# Testing the setup

If you want to test, if everything is working, simply send a mail to mailtest@unlocktheinbox.com and you will get an immediate response with the results of the DKIM check.