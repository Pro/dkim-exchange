## Releases

| Release Date | Version | Change(s) |
| :--- | :----: | :---- |
| 18.12.2026 | 3.5.0.0 | 3.4.0 was the Windows Forms tool plus the Exchange agent. 3.5.0.0 targets Exchange Server SE, replaces the GUI with the `DkimSigner` PowerShell module, and adds tests, CI, package hashes, key-folder permissions, and safer settings reload. Also (at least in dreams) we make fork on maintaniner
| 04.2022 | 3.4.0 | Last release of [Pro/dkim-exchange](https://github.com/Pro/dkim-exchange). Use this version for Exchange 2019, 2016 CU13 and later, or 2013 CU23 and later. |
| 12.10.2021 | 3.3.4 | New: Added support for Exchange 2016 CU22 (thanks [MisterSausage](https://github.com/MisterSausage))<br>New: Added support for Exchange 2019 CU11 (thanks [MisterSausage](https://github.com/MisterSausage)) |
| 14.07.2021 | 3.3.3 | New: Added support for Exchange 2016 CU21 (thanks [MisterSausage](https://github.com/MisterSausage))<br>New: Added support for Exchange 2019 CU10 (thanks [MisterSausage](https://github.com/MisterSausage)) |
| 26.03.2021 | 3.3.2 | New: Added support for Exchange 2016 CU20<br>New: Added support for Exchange 2019 CU9 |
| 24.09.2020 | 3.2.9 | New: Added support for Exchange 2016 CU19<br>New: Added support for Exchange 2019 CU8<br>New: Add local DNS lookup option (Refer to [#322](https://github.com/Pro/dkim-exchange/pull/322), thanks [Luckyvb](https://github.com/Luckyvb))<br>Fix: Outdated build number in ExchangeDkimSigner.dll causing false new version notifications ([#321](https://github.com/Pro/dkim-exchange/issues/321)) |
| 24.09.2020 | 3.2.8 | Bug fixes ([#317](https://github.com/Pro/dkim-exchange/issues/317) / [#319](https://github.com/Pro/dkim-exchange/issues/319) / [#320](https://github.com/Pro/dkim-exchange/issues/320)) |
| 24.09.2020 | 3.2.7 | New: Added support for Exchange 2016 CU18<br>New: Added support for Exchange 2019 CU7 |
| 01.08.2020 | 3.2.6 | Fixed various build issues which were introduced in v3.2.5 |
| 27.06.2020 | 3.2.5 | New: Added support for Exchange 2016 CU17<br>New: Added support for Exchange 2019 CU6 |
| 24.03.2020 | 3.2.4 | New: Added support for Exchange 2016 CU16<br>New: Added support for Exchange 2019 CU5 |
| 08.01.2020 | 3.2.3 | New: Added support for Exchange 2016 CU15<br>New: Added support for Exchange 2019 CU4 |
| 08.11.2019 | 3.2.2 |  New: Added support for Exchange 2019 CU3 |
| 20.10.2019 | 3.2.1 |  New: Added support for Exchange 2016 CU14 |
| 16.04.2019 | 3.2.0 |  New: Added support for Exchange 2013 CU22<br>New: Added support for Exchange 2016 CU11<br>New: Added support for Exchange 2016 CU12<br>New: Added support for Exchange 2019 Preview<br>New: Added support for Exchange 2019 RTM<br>New: Added support for Exchange 2019 CU1 |
| 23.08.2018 | 3.1.1 |  New: Added support for Exchange Exchange 2013 CU21<br>New: Added support for Exchange 2016 CU10
| 31.05.2018 | 3.1.0 |  New: Added support for Exchange Exchange 2013 CU20<br>New: Added support for Exchange 2016 CU9<br>Fix: Ignore Unknown header in header to sign list ([#177](https://github.com/jstedfast/MimeKit/issues/177))<br>Fix: Update through GUI not working due to SSL issue ([#224](https://github.com/jstedfast/MimeKit/issues/224)) |
| 12.10.2017 | 3.0.12 | New: Added support Exchange 2016 CU6<br>New: Added support Exchange 2016 CU7 |
| 12.10.2017 | 3.0.11 | New: Support for Exchange 2013 SP1 CU17<br>New: Support for Exchange 2013 SP1 CU18 |
| 24.05.2017 | 3.0.10 | New: Support for Exchange 2013 SP1 CU16 |
| 23.04.2017 | 3.0.9 |  New: Support for Exchange 2016 CU5<br>Fix: Sort list of domains in Configuration tool |
| 22.12.2016 | 3.0.8 |  New: Support for 2007 SP3 RU21 & 2013 SP1 CU15 & 2016 CU4 | 
| 26.10.2016 | 3.0.7 |  New: Support for Exchange 2013 CU14 |
| 25.09.2016 | 3.0.6 |  New: Support for Exchange 2016 CU3 |
| 09.09.2016 | 3.0.5 |  New: Support for Exchange 2013 SP1 CU13 |
| 13.07.2016 | 3.0.4 |  New: Support for Exchange 2016 CU2 |
| 29.03.2016 | 3.0.3 |  New: Support for Exchange 2013 SP1 CU12 and 2016 CU1 |
| 27.02.2016 | 3.0.2 |  Fix: Updated to MimeKit 1.2.21 (Fix to not enforce 7bit encoding of the body: https://github.com/jstedfast/MimeKit/issues/224)<br>Fix: Now using system variable for Program Files Folder install location instead of hard-coded `C:\Program Files` |
| 17.01.2016 | 3.0.1 |  New: Switched to MimeKit implementation for DKIM signer<br>New: Better handling of private key reading and generation. Now using OpenSSL format<br>New: The configurator now checks if the public key in the DNS record matches the suggested value<br>New: The Control Panel now contains a link to the DKIM signer configurator<br>New: The DKIM signer can now be uninstalled using `Program and Features` from the control panel<br>New: Support for Exchange 2013 SP1 CU11<br>Fix: Various GUI improvements and smaller fixes<br>Fix: Agent 'Exchange DkimSigner' went async ([#112](https://github.com/jstedfast/MimeKit/issues/112))<br>Fix: GUI issues when running Exchange 2007 ([#104](https://github.com/jstedfast/MimeKit/issues/104)) |
| 30.10.2015 | 2.1.8 |  New: Support for Exchange 2016 RTM<br>Fix: Performance improvement by creating DKIM signer only once ([#103](https://github.com/jstedfast/MimeKit/issues/103) and [#95](https://github.com/jstedfast/MimeKit/issues/95))<br>Fix: Empty FromAddress (e.g. in NDR) is now handled correctly ([#99](https://github.com/jstedfast/MimeKit/issues/99))<br>Fix: Fixed install/upgrade taking wrong .exe after download ([#102](https://github.com/jstedfast/MimeKit/issues/102)) |
| 22.09.2015 | 2.1.7 |  New: Support for Exchange 2013 SP1 CU10 |
| 11.09.2015 | 2.1.6 |  Fix: Event Log Message `did not call Resume on the new thread` ([#97](https://github.com/jstedfast/MimeKit/issues/97)) |
| 21.08.2015 | 2.1.5 |  New: Support for Exchange 2016 Preview<br>New: Support for Exchange 2013 SP1 CU9<br>New: `--debug` command line parameter for debug tab<br>Fix: Check DNS TXT record (support multiline)<br>Fix: Better GUI multithreading<br>Fix: Improved install process<br>Fix: Improved domain lookup in DKIM Signer |
| 26.03.2015 | 2.1.4 |  New: Support for Exchange 2013 SP1 CU8<br>Fix: Transparent background colors exception |
| 28.12.2014 | 2.1.3 |  Fix: Update aborted with error that file can't be overwritten ([#73](https://github.com/jstedfast/MimeKit/issues/73))<br>New: Remember KeySize and show correct key size for existing keys<br>New: Support for Exchange 2013 SP1 CU7 |
| 27.11.2014 | 2.1.2 |  Fix: update/install from GUI not working (ZIP extraction failed). Introduced in 2.1.0 |
| 27.11.2014 | 2.1.1 |  New: GUI shows now full changelog, including previous versions<br>Fix: Performance improvement for big attachments ([#68](https://github.com/jstedfast/MimeKit/issues/68)) |
| 27.11.2014 | 2.1.0 |  New: Support for PEM and DER encoded private keys<br>New: Added Debug log level<br>Fix: If subdomain and domain defined, uses wrong key ([#67](https://github.com/jstedfast/MimeKit/issues/67))<br>Fix: Other small bugfixes |
| 17.09.2014 | 2.0.3 |  Fix: Wrong signature if subject contained colon and spaces ([#62](https://github.com/jstedfast/MimeKit/issues/62)) |
| 11.09.2014 | 2.0.2 |  New: The signer can now be configured through the GUI instead of manual XML editing<br>New: Installation, Update and Uninstall is now done by a simple click within GUI<br>New: Private key support (PEM, DER, XML)<br>New: Set agent priority through GUI<br>New: View Agent event log within GUI<br>Fix: Removed RecipientRule and SenderRule causing trouble when signing emails |
| 21.03.2014 | 1.8.3 | 	Fix: RecipientRule now matching whole address<br>Fix: Invalid E-Mail address doesn't cause a crash anymore. Rule will be ignored if error.<br>Fix: E-Mail address parsing in .NET 3.5 (Exchange 2007 & 2010) |
| 19.03.2014 | 1.8.2 |  Fix: recipient rule not evaluated correctly ([#26](https://github.com/jstedfast/MimeKit/issues/26)) |
| 12.03.2014 | 1.8.1 |  Fix: simple/simple signing fail introduced in version 1.7.0 |
| 12.03.2014 | 1.8.0 |  New: 'Sender' config parameter |
| 07.03.2014 | 1.7.0 |  New: relaxed canonicalization (Thanks to @AlexLaroche) |
| 04.02.2014 | 1.6.0 |  New: `Rule` config parameter |
| 18.01.2014 | 1.5.2 |  Fix: message subject and body unicode encoding bug<br>New: support for Exchange 2013 CU1, CU2, CU3 |
| 27.11.2013 | 1.5.1 |  New: support for Exchange 2013 |
| 26.11.2013 | 1.5 |    Changed configuration file for better reading<br>New: compiled files for Exchange 2010 SP1&SP2<br>New: install and uninstall script
| 08.11.2013 | 0.5 |    Changed build structure to do a batch build for different Exchange versions.<br>New: Build for Exchange 2010 and Exchange 2007. |
| 24.02.2013 | |    	New: multi domain support |
