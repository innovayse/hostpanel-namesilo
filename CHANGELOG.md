# Changelog

All notable changes to this plugin are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the plugin follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [1.0.0]

The first release; the version in `plugin.json` and the project is 1.0.0, and the release tag is `v1.0.0`.

### Added

- NameSilo registrar plugin published by Innovayse: availability, prices, register, transfer, renew, nameservers, lock,
  auto renew, privacy, contacts, DNS records, e-mail forwarding and WHOIS through the NameSilo reseller API.
- Built on `Hostpanel.Sdk` 3.19.0, manifest version 2, for host 0.12.0 or later; contact phones use the structured `RegistrarContact.PhoneNumber` when the host provides it. Not yet tested against the vendor's test environment.
