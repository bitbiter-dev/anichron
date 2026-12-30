<h1 align="center">Anichron</h1>

<p align="center"><b>On this day, years ago. As stories. On your own server.</b></p>

<p align="center"><a href="#quick-start">Quick start</a> · <a href="docs/self-hosting.md">Self-hosting</a> · <a href="https://github.com/bitbiter-dev/anichron/milestones">Roadmap</a> · <a href="#documentation">Docs</a></p>

<p align="center">
  <a href="https://github.com/bitbiter-dev/anichron/actions/workflows/ci.yml"><img src="https://github.com/bitbiter-dev/anichron/actions/workflows/ci.yml/badge.svg?branch=master" alt="CI"></a>
  <a href="https://bitbiter-dev.github.io/anichron/coverage/"><img src="https://raw.githubusercontent.com/bitbiter-dev/anichron/badges/coverage.svg" alt="Coverage"></a>
  <a href="https://bitbiter-dev.github.io/anichron/mutation/mutation-report.html"><img src="https://img.shields.io/endpoint?url=https%3A%2F%2Fraw.githubusercontent.com%2Fbitbiter-dev%2Fanichron%2Fbadges%2Fmutation.json" alt="Mutation"></a>
  <a href="https://github.com/bitbiter-dev/anichron/milestones"><img src="https://img.shields.io/badge/status-alpha-orange" alt="Status: alpha"></a>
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
    <img src="docs/images/readme/settings-light.png" alt="Settings: a greeting, the library's stacks and Appearance" width="250">
  </picture>
  <br>
  <sub>Sample photos: CC0, from Wikimedia Commons (<a href="tools/media/showcase/README.md">credits</a>).</sub>
</p>

> [!WARNING]
> **Alpha.** No release is tagged yet, so run the `edge` images, the latest `master` build. Expect breaking changes before `v1.0.0-beta.1`.

> [!NOTE]
> Anichron only reads your photos: each library is mounted read-only.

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
| **Languages** | [`languages.ts`](src/Anichron.UI/src/i18n/languages.ts) |
| **Themes** | Light, dark, system |
| **Glass** | Each person sets how clear or frosted the floating bar, buttons and toasts are |
| **Animations** | Each person turns the story's opening, year change and star, like and hide flourishes on or off, with a preview |
| **Transcoding** | Hardware first, then software: [`VideoCodec`](src/Anichron.Worker/Ingestion/Proxy/VideoCodec.cs) |
| **Formats** | [`MediaFormats`](src/Anichron.Worker/Ingestion/MediaFormats.cs) |

## Planned

| Feature | Milestone |
|---|---|
| Monthly, seasonal and yearly recaps | [Epic 8](https://github.com/bitbiter-dev/anichron/milestone/7) |
| A daily notification linking to today's memories | [Epic 9](https://github.com/bitbiter-dev/anichron/milestone/5) |

## Quick start

```bash
git clone https://github.com/bitbiter-dev/anichron && cd anichron
cp src/.env.example src/.env    # fill it in as its comments say
# mount your photos in src/docker-compose.yml and give the Worker its proxy folder (self-hosting guide, "Storage")
docker compose -f src/docker-compose.yml up -d
docker compose -f src/docker-compose.yml logs anichron-migrate    # the admin's temporary password
```

Open http://localhost:8080 and sign in as `admin`. The rest: **[self-hosting guide](docs/self-hosting.md)**.

## Requirements

| | |
|---|---|
| **Runtime** | Docker Compose; PostgreSQL included |
| **Host** | amd64 or arm64 (QuickSync: amd64 only) |
| **HTTPS** | Required, except on `localhost` |

## Supported browsers

[Baseline Widely available](https://web.dev/baseline) ([ADR 0027](docs/adr/0027-the-ui-supports-baseline-widely-available.md)), resolved from the browserslist query in [`package.json`](src/Anichron.UI/package.json), and Firefox for iOS.

<!-- browser-support:start -->
| | Browser | Oldest supported |
|---|---|---|
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/safari-ios/safari-ios_48x48.png" alt="" width="24" height="24"> | Safari on iOS | 17.5 |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/safari/safari_48x48.png" alt="" width="24" height="24"> | Safari | 17.5 |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/chrome/chrome_48x48.png" alt="" width="24" height="24"> | Chrome | 125 |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/chrome/chrome_48x48.png" alt="" width="24" height="24"> | Chrome for Android | 125 |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/edge/edge_48x48.png" alt="" width="24" height="24"> | Edge | 125 |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/firefox/firefox_48x48.png" alt="" width="24" height="24"> | Firefox | 127 |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/firefox/firefox_48x48.png" alt="" width="24" height="24"> | Firefox for Android | 127 |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/firefox/firefox_48x48.png" alt="" width="24" height="24"> | Firefox for iOS | Current version, on iOS 17.5 or later |
<!-- browser-support:end -->

## Documentation

<p align="center">
  <a href="docs/self-hosting.md">Self-hosting</a> · <a href="docs/architecture/">Architecture</a> · <a href="docs/adr/">Decisions</a> · <a href="docs/development.md">Development</a> · <a href="CONTRIBUTING.md">Contributing</a> · <a href="LICENSE">AGPL-3.0</a>
  <br>
  <sub>A solo project: bug reports welcome, pull requests not accepted.</sub>
</p>
