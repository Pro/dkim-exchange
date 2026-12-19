# Supported versions

DKIM Signing Transport Agent for Exchange Server SE 3.5.x supports **Exchange Server Subscription Edition (SE)** RTM and later.

Exchange SE keeps the 15.2 version number. Builds below 15.2.2562.17 are Exchange 2019 and are not supported by 3.5.x.

| Exchange Version | Release | Version/Build | .NET Framework |
| ---------------- | :-----: | :-----------: | :------------: |
| Exchange Server SE | RTM | 15.2.2562.17 and later security updates | 4.8, or 4.8.1 on Windows Server 2022 and 2025 |
| Exchange Server SE | CU1 | 15.2.2956.4 and later security updates | 4.8, or 4.8.1 on Windows Server 2022 and 2025 |

Windows Server 2019, 2022 and 2025 are the operating systems Microsoft supports for Exchange Server SE. This project needs .NET Framework 4.8 or later.

## Earlier Exchange versions

| Exchange Version | Use this release |
| ---------------- | ---------------------------- |
| Exchange Server 2019, 2016 CU13 and later, or 2013 CU23 and later | [3.4.0](https://github.com/Pro/dkim-exchange/releases/tag/v3.4.0) |
| Older Exchange versions | [3.3.4](https://github.com/Pro/dkim-exchange/releases/tag/v3.3.4) |

The configuration tool in 3.4.0 and earlier checks [Pro/dkim-exchange](https://github.com/Pro/dkim-exchange) for updates, so it will not offer 3.5.x.
