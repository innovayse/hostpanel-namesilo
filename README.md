# Innovayse.Hostpanel.Plugins.NameSilo

A Hostpanel registrar plugin for [NameSilo](https://www.namesilo.com), built on the public `Hostpanel.Sdk` (3.19.0) and
shipped as a signed plugin package. It is not part of the host repository. It implements `IRegistrarOperationsPlugin`,
`IRegistrarWhoisPlugin` and `IRegistrarEmailForwardingPlugin`. `IRegistrarDnsManagementPlugin` is left out because
NameSilo has no DNS management switch.

- `src/Innovayse.Hostpanel.Plugins.NameSilo`: the plugin (`plugin.json` is the manifest).
  - `Api`: the HTTP client (GET, key in the query string, never logged), reply envelope and codes.
  - `Orders`, `Domains`, `Contacts`, `Dns`, `Forwarding`: one service per area. `NameSiloRegistrarPlugin` only routes
    calls to them.
- `tests/Innovayse.Hostpanel.Plugins.NameSilo.Tests`: xunit tests against a local `StubHttpServer`. Success bodies
  come from the API reference, and failure bodies are marked as not documented.
- `docs/registrars/namesilo.md`: the operator page, with the testing status and the list of unverified API details.

API source: the NameSilo API reference at https://www.namesilo.com/api-reference. Each operation page is published
at `https://www.namesilo.com/api-reference/pages?uid=<group>/<operation>`. See the operator page for what could not
be verified.

**Status:** not built or run yet. Build and run the tests in the dev containers, then follow "Before going live" on the
operator page.

## Host requirement

The plugin needs Hostpanel **0.12.0** or later (`minHostVersion`), the first host release that ships
`Hostpanel.Sdk` 3.19.0 according to the SDK's `PluginSdkHostReleases` table. The SDK is pinned to exactly 3.19.0 in
`Directory.Packages.props`; moving the pin means moving `minHostVersion` with it.

## Settings

Configured on the Integrations page after installing the plugin. The full operator guide is
[docs/registrars/namesilo.md](docs/registrars/namesilo.md).

| Key | Type | Required | Meaning |
|---|---|---|---|
| `apiKey` | secret | yes | The key from the API Manager page of the NameSilo account. Stored encrypted and never logged. |
| `accountName` | text | no | The NameSilo user name, for reference only; NameSilo authenticates by API key. |
| `sandbox` | boolean | no | Sends every call to the sandbox address below and never to the live API; default off. |
| `sandboxUrl` | url | no | The HTTPS base address of the sandbox API, ending in `/api/`. Required in sandbox mode. |

## Testing status

Tested against vendor test environment: not yet.

The unit tests run the plugin against a local stub of the NameSilo API. Before the first live use, run through the
assumptions listed above and in the operator guide on a NameSilo test account.

## Marketplace listing

The cover and three screenshots are in `screenshots/` (1600 by 1000, WebP) and ship in the package; their editable SVG
sources are in `design/`. They are mockups of this plugin's own Hostpanel screens: the settings, the order flow and the
domain page. Only generic example data is shown.

## Brand assets

The plugin icon, the cover and the screenshots show the NameSilo logo, unaltered, as NameSilo publishes it on its own
website. NameSilo has no press page. The wordmark is `https://www.namesilo.com/static/assets/img/logo-light.svg` and the
icon is `https://www.namesilo.com/favicon.ico`. The icon is the single 201 by 201 frame of that file written out as a
PNG with its pixels unchanged. The design sources in `design/` use the wordmark's path data and colors character for
character inside a nested `<svg>`, and the cover and the screenshots are rendered from them at 1600 by 1000.
`BrandAssetsTests` pins the icon bytes and the path data and the colors. The NameSilo name and logo belong to their owner
and are used here only to identify the service this plugin connects to; they are not licensed under this repository's
license.

## Development

Rules for changing this repository are in [rules/](rules/README.md). Build and test in a container with the
repository's `.editorconfig`; warnings are errors:

```bash
dotnet build -p:NuGetAudit=false
dotnet test --no-build
```

CI (`.github/workflows/ci.yml`) builds, tests and stages the unsigned package on every pull request. Releases are made
only by a maintainer by pushing a `vX.Y.Z` tag: `.github/workflows/release.yml` builds, tests, packs, signs the package
with the `PLUGIN_SIGNING_KEY` secret of the protected `release` environment, attaches the zip to the GitHub release
and uploads it to the marketplace, as described in [rules/plugin.md](rules/plugin.md).

License: proprietary, all rights reserved by Innovayse (see `LICENSE`).
