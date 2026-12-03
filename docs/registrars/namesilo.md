# NameSilo

The NameSilo plugin registers, transfers and renews domains through the NameSilo reseller API, and manages
nameservers, the registrar lock, automatic renewal, WHOIS privacy, contacts, DNS records and e-mail forwards.

> **Testing status:** this plugin has **not** been tested against NameSilo's sandbox or live API yet. Its unit tests run
> against a local stub server with reply bodies taken from the NameSilo API reference. Run the checks under
> "Before going live" with sandbox credentials before you sell domains.

## What you need from NameSilo

| Plugin setting | Where it comes from |
|---|---|
| API key | **Account > API Manager** in your NameSilo account. If you restrict the key to IP addresses, add the public addresses of your panel servers. |
| Account user name (optional) | Your NameSilo user name, for your own reference. NameSilo authenticates by API key only; the panel needs the field to build the registrar connection. |
| Sandbox mode | Sends every call to the sandbox address and never to the live API. |
| Sandbox API address | The HTTPS base address NameSilo gives you with sandbox credentials (ask NameSilo support for them), ending in `/api/`. Required in sandbox mode; ignored otherwise. |

The panel stores the API key encrypted. NameSilo takes the key in the request address, so the plugin never logs a
request address, never puts one in an error message, and never returns the API's own error text.

Fund the NameSilo account or add a verified card: registrations, transfers and renewals are paid from it.

## What the plugin does

| Panel action | NameSilo operation |
|---|---|
| Check availability | `checkRegisterAvailability` (a premium name carries its price) |
| TLD prices | `getPrices`, one-year prices in USD |
| Register | `getDomainInfo` first, then `registerDomain` |
| Transfer in | `getDomainInfo` and `checkTransferStatus` first, then `transferDomain`; the order polls until the domain is in the account |
| Renew | `getDomainInfo` first (compares the expiry), then `renewDomain` |
| Nameservers | `changeNameServers` (2 to 13 names) |
| Registrar lock | `domainLock` / `domainUnlock` |
| Automatic renewal | `addAutoRenewal` / `removeAutoRenewal` |
| WHOIS privacy | `addPrivacy` / `removePrivacy` |
| Contacts | `contactList` to read; `contactAdd` + `contactDomainAssociate` to change |
| Outgoing transfer | `domainUnlock`, then `retrieveAuthCode` (NameSilo e-mails the code to the administrative contact) |
| DNS records (A, AAAA, CNAME, MX, TXT) | `dnsListRecords`, `dnsAddRecord`, `dnsUpdateRecord`, `dnsDeleteRecord` |
| E-mail forwards | `listEmailForwards`, `configureEmailForward`, `deleteEmailForward` |
| WHOIS lookup | `whoisInfo` |
| Test connection | `getAccountBalance` |

Not offered by the NameSilo API, so the panel shows them as not supported: reading the EPP code (NameSilo only
e-mails it), cancelling a transfer in, the domain-wide e-mail forwarding switch, the DNS management switch, and SRV
and CAA records (their listed form is not documented).

## Retries and failing safely

NameSilo has no idempotency key. Before every paid order the plugin reads the domain back from the account, so a
retry after a lost answer finds the domain and reports it as already done instead of paying twice. A renewal is
already done when the expiry NameSilo reports is at or past the old expiry plus the years ordered.

When NameSilo cannot be reached or does not answer in 30 seconds, the plugin reports nothing: the order stays pending
and the panel retries. A domain is reported registered only when NameSilo confirmed the order.

Reply 301 or 302 to a registration or transfer means NameSilo placed the order with your account's default
nameservers or default contact profile. The plugin logs it as a warning. To have NameSilo reject such orders instead,
change the setting on the **Reseller Manager** page.

Contact changes create a new contact profile and assign it to the domain. The plugin never edits a profile in place,
because other domains may share it. NameSilo applies the assignment asynchronously.

## Registry specific fields

.US needs a nexus category and an application purpose, .EU a country of citizenship. The panel asks for them from the
manifest's `domainFields`. For .CA, set a **Default .ca Profile** in your NameSilo account.

## Before going live

1. Ask NameSilo for sandbox credentials. Turn on sandbox mode, enter the sandbox address and key, and run **Test
   connection**.
2. Register a domain in the sandbox, then repeat the order: the second order must show as already done, and the
   sandbox account must hold the domain once.
3. Renew it, change nameservers, lock and unlock it, change its contact, add and delete a DNS record and an e-mail
   forward.
4. Confirm the items under "Not verified against the API" below. Update this page and the plugin if any differ.
5. Turn off sandbox mode, enter the live key, and run **Test connection**.

## Not verified against the API

The API reference pages for these points could not be read when the plugin was written. The behaviour is
conservative, but check each one in the sandbox:

- `changeNameServers`: operation name and `ns1`..`ns13` parameters (taken from `registerDomain`).
- Reply codes other than 300, 301, 302 and 250 to 253 are not documented. Any other code is a failure. For an order,
  the plugin then reads the domain back before it answers.
- The `getDomainInfo` reply for a domain outside the account is not documented. Any code other than 300 counts as
  "not in this account".
- `dnsAddRecord` with an empty `rrhost` for the zone apex.
- Prices and premium prices are assumed to be in USD.
- `whoisInfo` returns no registrant, so the WHOIS result leaves it empty.
- `transferDomain` has no years parameter, so a transfer for more than one year is refused.
