# Updating the Transport Agent

To update, extract the new `dkim-exchange-<version>.zip` and run `Install-DkimSigner` from the extracted `DkimSigner` module. Settings and keys in `C:\Program Files\Exchange DkimSigner` are kept.

## Updating from version 2.* to 3.*

If you are updating the agent from version 2.* to 3.* you may need to recreate your private key and update the DNS record correspondingly if you used the .xml key format.
We now switched to another key library which doesn't support the .xml format anymore.

To recreate your private key, run `New-DkimSignerKey` for each domain and point `Set-DkimSignerDomain` at the new file. Make sure to update the DNS too.

Additionally, the `Message-ID` header field changed its name. In `settings.xml`, or with `Set-DkimSignerConfig -HeadersToSign`, remove the `Message-ID` entry from the headers to sign and add `MessageId`.

# Updating Exchange Server

Before you update the Exchange Server, you have to make sure that the DKIM Signing Transport Agent for Exchange Server SE version is compatible with the new Exchange Version. Thus the following steps are suggested to avoid any Upgrade problems:

1. Disable the agent with `Disable-TransportAgent -Identity "Exchange DkimSigner"`
2. Update the Exchange Server
3. Update the agent with `Install-DkimSigner`
4. Re-enable the agent with `Enable-TransportAgent -Identity "Exchange DkimSigner"`

# Requesting New Builds

We aim to supply new builds within a short period of time from Microsoft releasing new cumulative updates, however sometimes we don't spot that a new version has been released (or simply need a nudge) so please check the [issues](https://github.com/Pro/dkim-exchange/issues) to see if anybody else has already requested a new version and if not, create a request stating which version (e.g. Exchange 2019) and which CU (Cumulative Update, e.g. CU8) you need a build for and we will do our best to provide one ASAP.