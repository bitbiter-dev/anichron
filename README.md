<h1 align="center">Anichron</h1>

<p align="center"><b>What you captured on this day, years ago, as stories on your phone.</b><br>Self-hosted. Your photos never leave your server.</p>

<p align="center">
  <a href="https://github.com/bitbiter-dev/anichron/actions/workflows/ci.yml"><img src="https://github.com/bitbiter-dev/anichron/actions/workflows/ci.yml/badge.svg?branch=master" alt="CI"></a>
  <a href="https://bitbiter-dev.github.io/anichron/coverage/"><img src="https://raw.githubusercontent.com/bitbiter-dev/anichron/badges/coverage.svg" alt="Coverage"></a>
  <a href="https://bitbiter-dev.github.io/anichron/mutation/mutation-report.html"><img src="https://img.shields.io/endpoint?url=https%3A%2F%2Fraw.githubusercontent.com%2Fbitbiter-dev%2Fanichron%2Fbadges%2Fmutation.json" alt="Mutation"></a>
  <a href="#status"><img src="https://img.shields.io/badge/status-alpha-orange" alt="Status: alpha"></a>
</p>

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/readme/home-dark.png">
    <img src="docs/images/readme/home-light.png" alt="Home: today's memory and the recent days" width="250">
  </picture>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/readme/story-dark.png">
    <img src="docs/images/readme/story-light.png" alt="The story viewer showing a photo from a year ago" width="250">
  </picture>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/readme/settings-dark.png">
    <img src="docs/images/readme/settings-light.png" alt="Settings: account, theme and language" width="250">
  </picture>
</p>

## Highlights

<table>
  <tr>
    <td width="33%"><b>On this day</b><br>Every day, its memories from past years, grouped by year.</td>
    <td width="33%"><b>Stories</b><br>Swipe, tap, hold to pause. Arrow keys on a desktop.</td>
    <td width="33%"><b>Live Photos and bursts</b><br>Live Photos play; a burst folds into one picture.</td>
  </tr>
  <tr>
    <td><b>Star, like, hide</b><br>Shape what comes back.</td>
    <td><b>Private per person</b><br>Each user's library and choices stay theirs.</td>
    <td><b>No cloud</b><br>Your disk, your server, <a href="LICENSE">AGPL-3.0</a>.</td>
  </tr>
</table>

| | |
|---|---|
| **App** | Installs to the home screen. Offline it shows only "Can't reach Anichron". |
| **Languages** | English, Deutsch, Deutsch (Schweiz) |
| **Themes** | Light, dark, system |
| **Transcoding** | Intel QuickSync → NVENC → software |
| **Formats** | [`MediaFormats`](src/Anichron.Worker/Ingestion/MediaFormats.cs) |

## Planned

| Feature | Milestone |
|---|---|
| Monthly, seasonal and yearly recaps | [Epic 8](https://github.com/bitbiter-dev/anichron/milestone/7) |
| A daily notification linking to today's memories | [Epic 9](https://github.com/bitbiter-dev/anichron/milestone/5) |

## Status

**Alpha.** No release is tagged yet: run the `edge` images, the latest `master` build. Progress: [Milestones](https://github.com/bitbiter-dev/anichron/milestones).

## Requirements

| | |
|---|---|
| **Runtime** | Docker Compose; PostgreSQL included |
| **Host** | amd64 or arm64 (QuickSync: amd64 only) |
| **HTTPS** | Required, except on `localhost` |

Set-up, storage, users and the reverse proxy: **[self-hosting guide](docs/self-hosting.md)**.

## Supported browsers

[Baseline Widely available](https://web.dev/baseline) ([ADR 0027](docs/adr/0027-the-ui-supports-baseline-widely-available.md)), resolved from the browserslist query in [`package.json`](src/Anichron.UI/package.json).

<!-- browser-support:start -->
| | Browser | Supported |
|---|---|---|
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/safari-ios/safari-ios_48x48.png" alt="" width="24" height="24"> | Safari on iOS | last 2½ years |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/safari/safari_48x48.png" alt="" width="24" height="24"> | Safari | last 2½ years |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/chrome/chrome_48x48.png" alt="" width="24" height="24"> | Chrome | last 2½ years |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/chrome/chrome_48x48.png" alt="" width="24" height="24"> | Chrome for Android | last 2½ years |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/edge/edge_48x48.png" alt="" width="24" height="24"> | Edge | last 2½ years |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/firefox/firefox_48x48.png" alt="" width="24" height="24"> | Firefox | last 2½ years |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/firefox/firefox_48x48.png" alt="" width="24" height="24"> | Firefox for Android | last 2½ years |
<!-- browser-support:end -->

## Documentation

[Self-hosting](docs/self-hosting.md) · [Architecture](docs/architecture/) · [Decisions](docs/adr/) · [Development](docs/development.md)

Anichron is a solo project: bug reports are welcome, pull requests are not ([CONTRIBUTING.md](CONTRIBUTING.md)). Licensed under [AGPL-3.0](LICENSE).
