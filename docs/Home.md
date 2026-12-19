# DKIM Signing Transport Agent for Exchange Server SE

This agent signs outgoing emails from Exchange Server SE according to the DKIM specifications. It uses the DKIM signer implementation from the [MimeKit](https://github.com/jstedfast/MimeKit) project.

We recommend setting up SPF and DMARC as well. Test the result with a service such as [DKIM Test](https://www.appmaildev.com/en/dkim).

Version 3.5.x is maintained in this repository. Documentation for 3.4.0 and earlier remains on the [original wiki](https://github.com/Pro/dkim-exchange/wiki).

## Table of contents

* [Supported versions](Supported-Versions.md)
  * [Changelog](Changelog.md)
* [Requirements](Requirements.md)
* [Installation](Installation.md)
* [Uninstalling](Uninstalling.md)
* [Updating/Upgrading](Updating-Upgrading.md)
* [Configuration](Configuration.md)
* [Transport agent internals](tranport-agent-internals.md)
* [Troubleshooting](Troubleshooting.md)
* [Contributing](Contributing.md)
* [AI usage](../AI.md)
* [Security policy](../SECURITY.md)
