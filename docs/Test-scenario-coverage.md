# Test scenario coverage

This page records how operator documentation on branch `b3.5.4.8` covers signing and configuration scenarios, and whether those scenarios use the reserved example domains `example.com`, `example.net`, and `example.org`.

`docs/Integration-Test-Edge.md` is a lab script. It uses `corp.test`, `ext.test`, `other.test`, and `old.test`. It is not the operator walkthrough.

## Domain usage

| Domain | Operator docs | Other docs |
| --- | --- | --- |
| `example.com` | `Configuration.md` PowerShell commands, domain list and remove samples, `settings.xml` sample, subdomain rule, `opendkim-genkey` | Internals, unit tests |
| `example.org` | Domain list and remove samples in `Configuration.md`, second `DomainElement` in the `settings.xml` sample | Unit tests |
| `example.net` | Not used | Not used |
| `sub.example.com` | Exact-match rule in `Configuration.md` | Internals |
| `corp.test` / `ext.test` / `other.test` | Not used | `Integration-Test-Edge.md` |

`example.net` does not appear in any documentation page. The PowerShell walkthrough in `Configuration.md` configures only `example.com`. The XML sample adds `example.org` with a different selector (`ex201302`) from the walkthrough (`selector1`).

A consistent operator set would use `example.com` and `example.org` as configured signing domains, and `example.net` as a sender domain that stays unsigned.

## Scenario coverage

Status meanings:

* **Covered**: the scenario is described, and the example domains used are enough for that scenario.
* **Partial**: the behavior is described, but the walkthrough is incomplete or does not use the example domains.
* **Missing**: the scenario is not documented for operators.

| Status | Scenario | Where | Domains | Gap |
| --- | --- | --- | --- | --- |
| Covered | Create a key, bind a domain, check DNS | `Configuration.md` PowerShell block | `example.com` | Only the first domain is shown. |
| Partial | Second signing domain on the same server | `Configuration.md` `settings.xml` sample | `example.com`, `example.org` | XML shows two domains. PowerShell never adds `example.org`. |
| Missing | Third signing domain | Nowhere in `docs/` | `example.net` unused | `example.net` does not appear in any documentation page. |
| Covered | List configured domains | `Configuration.md` Domains section | `example.com`, `example.org` | Sample `Get-DkimSignerDomain` output is shown. |
| Covered | Remove a domain and leave the others signing | `Configuration.md` Domains section | `example.com`, `example.org` | Sample removes `example.org` and keeps `example.com`. |
| Missing | Publish the DNS TXT record | `Configuration.md` mentions `selector._domainkey.domain` | no FQDN example | No sample such as `selector1._domainkey.example.com`. |
| Covered | Subdomain is not signed by the parent key | `Configuration.md`, `tranport-agent-internals.md` | `example.com`, `sub.example.com` | Covered. Matching is exact. |
| Partial | Unconfigured sender domain stays unsigned | `Integration-Test-Edge.md` only | `other.test`, not `example.net` | Operator docs never say mail from `example.net` is unsigned when only `example.com` and `example.org` are configured. |
| Partial | Envelope domain differs from the From header | `Configuration.md`, `Integration-Test-Edge.md` | no `example.com` / `example.org` addresses | The rule is described. There is no operator example such as envelope `a@example.com` and From `b@example.net`. |
| Partial | Case-insensitive domain match | `tranport-agent-internals.md` | `Example.COM`, `example.com` | Only on the internals page, not in `Configuration.md`. |
| Partial | `RequireInternalSender` on or off | `Configuration.md` | none | Behavior is described without a mailbox example on `example.com`. |
| Partial | One domain key missing, the other still signs | `Configuration.md` | none | The reload rule is stated. It is not shown with `example.com` kept and `example.org` skipped. |
| Covered | Export and import settings and keys | `Configuration.md` | none needed | The zip round trip is documented. Domain names are not required. |
| Partial | Upgrade from XML keys, recreate keys per domain | `Updating-Upgrading.md` | none | Says run `New-DkimSignerKey` for each domain, without `example.com` and `example.org`. |

Counts: 14 scenarios, 5 covered, 7 partial, 2 missing.

## Related operator gaps

These items were noted in the same documentation review. They are not example-domain scenarios.

* The `settings.xml` sample lists `Message-ID`. Default headers and `Updating-Upgrading.md` use `MessageId`. The agent accepts both names after hyphens are removed.
* `Home.md` and `_Sidebar.md` do not link `Integration-Test-Edge.md`.
* `Configuration.md` tests with `mailtest@unlocktheinbox.com`. `Home.md` points at DKIM Test on appmaildev.
* `Updating-Upgrading.md` still asks for new builds through issues on `Pro/dkim-exchange` and older Exchange cumulative updates.
