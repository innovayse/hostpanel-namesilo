# The plugin

> **Required:** every member documented, every block braced, every change tested.
> [documentation.md](documentation.md) · [code-style.md](code-style.md) · [testing.md](testing.md)

This repository holds one Hostpanel registrar plugin, published by Innovayse. The plugin contract
is the `Hostpanel.Sdk` NuGet package, pinned to one released version in
`Directory.Packages.props`. Move the pin deliberately, with a `CHANGELOG.md` entry, and move
`minHostVersion` with it (see the manifest below).

## Layout

```
src/Innovayse.Hostpanel.Plugins.NameSilo/
  plugin.json                  the manifest the host reads
  NameSiloRegistrarPlugin.cs   the entry point
  Api, Configuration, Contacts, Dns, Domains, Enums, Forwarding, Orders
tests/Innovayse.Hostpanel.Plugins.NameSilo.Tests/   the tests, plus Support/
```

The code is grouped by feature today, not yet by the Domain, Application and Infrastructure layers
of the house layout. A move to those layers is a separate change with its own architecture test;
until then the rule that holds is the one below: the entry point composes the plugin, and nothing
but the API client talks to the vendor.

## The manifest (`plugin.json`)

- `id` is the plugin id: lower case, digits and single hyphens, never changed after release.
- `author` is `Innovayse`. `type` is `Registrar`. `sdkVersion` is the version of the manifest format the host accepts
  (`1.0`), not the version of the `Hostpanel.Sdk` package; the package version is the one pinned in
  `Directory.Packages.props`.
- `minHostVersion` is the first host release that ships the pinned SDK, read from the SDK's
  `PluginSdkHostReleases` table: SDK 3.19.0 is first shipped by host 0.12.0. It is a host version, never an SDK
  version. `PluginManifestTests` pins it.
- `entryPoint` is the full name of `NameSiloRegistrarPlugin` and must be updated if the class moves.
- `settings` declares every setting the code reads. A secret setting has `"type": "secret"`; the host
  stores it encrypted and never shows it again. `PluginManifestTests` checks the credentials are secrets.
- `license`, `permissions`, `documentationUrl` and `supportUrl` are stated; `ReleaseMetadataTests` checks them.
- `version` equals `<Version>` in the project file and the release tag, without the `v`.

## What a plugin may and may not do

- **Never carry the host's assemblies.** The SDK and every package the host provides are referenced with
  `ExcludeAssets="runtime"`: the host already loads them, and a second copy breaks every cast.
  The host also refuses a package holding an assembly it reserves. The package holds exactly
  the plugin assembly, `plugin.json`, `CHANGELOG.md`, `assets/icon.svg` (the icon the manifest names) and the `screenshots/` images before signing.
- **Read settings through `IConfiguration` only.** The host hands the plugin a configuration containing its own
  settings and nothing else.
- **Never log or report a credential, a token or a vendor response body.**
- **A retried order never registers, transfers or renews twice.** Look the domain up before sending an order again.
- **Refusals and missing domains are outcomes**, never exceptions. Throw only when the result is unknown, so the host
  retries.
- **Test mode never reaches the live API.** A test-mode connection without a test address is refused before any call.
- **No outbound call except to the vendor's own hosts.**
- **No external product names, internal system names or real customer data** in code, comments,
  fixtures or documentation.

## Signing and release

An uploaded package carries a detached Ed25519 signature, `plugin.sig`, at its root. The host
verifies it at install and before load against the public keys its operator trusts. The
private key never enters this repository, a pull request or a developer machine.

1. Bump `<Version>` in the project file, `version` in `plugin.json`, and add a `CHANGELOG.md` section headed `## [X.Y.Z]` with at least 10 characters of notes: the file ships inside the package, the marketplace shows that section as the release notes, and the release stops without it.
2. Merge to `main`; `ci.yml` must be green (build with warnings as errors, tests, package check).
3. Push the tag `vX.Y.Z`. `release.yml` verifies the tag equals the project and manifest versions,
   builds and tests, then stops at the protected `release` environment, which needs a reviewer.
4. After approval the job stages the two files, builds the signer from a pinned commit of the
   public Hostpanel repository (`HOSTPANEL_SIGNER_REF`), signs the folder with the environment
   secrets `PLUGIN_SIGNING_KEY` (the base64 of the 32-byte private key) and
   `PLUGIN_SIGNING_KEY_ID`, zips `plugin.json`, the assembly and `plugin.sig`, and attaches the
   zip and its SHA-256 to a GitHub release.
   The `publish` job then uploads that same zip, downloaded from the release, to the plugin
   marketplace with `HOSTPANEL_PLUGINS_API_KEY`; a re-run reuses the release and never signs twice.
5. Operators add the public key under the host's `PluginSigning:OperatorKeys` (key id and the
   base64 of the 32-byte public key), then upload the zip on the Plugins page.

The signer is pinned to a commit, never a branch, so the tool that touches the key cannot change
under a release. The signing format is the host's own; a plugin repository never reimplements it.
Removing a trusted key is the only revocation today, and an older signed version stays
installable for as long as its key is trusted.
