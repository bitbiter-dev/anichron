# Anichron

[![CI](https://github.com/bitbiter-dev/anichron/actions/workflows/ci.yml/badge.svg?branch=master)](https://github.com/bitbiter-dev/anichron/actions/workflows/ci.yml)
[![Coverage](https://raw.githubusercontent.com/bitbiter-dev/anichron/badges/coverage.svg)](https://bitbiter-dev.github.io/anichron/coverage/)
[![Mutation](https://img.shields.io/endpoint?url=https%3A%2F%2Fraw.githubusercontent.com%2Fbitbiter-dev%2Fanichron%2Fbadges%2Fmutation.json)](https://bitbiter-dev.github.io/anichron/mutation/mutation-report.html)
[![Status: alpha](https://img.shields.io/badge/status-alpha-orange)](#status)

A self-hosted photo and video flashback app. Anichron crawls your photo folders and shows what you captured on this day in past years, as Instagram Story-style stories on your phone.

<p>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/readme/home-dark.png">
    <img src="docs/images/readme/home-light.png" alt="Home: today's memories, grouped by year" width="260">
  </picture>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/readme/story-dark.png">
    <img src="docs/images/readme/story-light.png" alt="The story viewer showing a photo from a year ago" width="260">
  </picture>
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/images/readme/settings-dark.png">
    <img src="docs/images/readme/settings-light.png" alt="Settings: account, theme and language" width="260">
  </picture>
</p>

## Status

Alpha. No release has been tagged yet, so there are no versioned images: run the `edge` images, the latest build of `master`. Follow progress in [Issues](https://github.com/bitbiter-dev/anichron/issues) and [Milestones](https://github.com/bitbiter-dev/anichron/milestones).

## Highlights

- Daily flashbacks grouped by year.
- Live Photos and burst grouping.
- Star, like or hide memories to shape future flashbacks.
- Multi-user: each person's library and interactions stay private to them.
- Hardware transcoding: Intel QuickSync, then NVENC, then software.
- Supported formats: the list in [`MediaFormats`](src/Anichron.Worker/Ingestion/MediaFormats.cs).
- No cloud dependency: your storage, your data, [AGPL-3.0](LICENSE).

## Planned

- Monthly, seasonal and yearly recaps: [Epic 8](https://github.com/bitbiter-dev/anichron/milestone/7).
- A daily notification with a link to today's memories: [Epic 9](https://github.com/bitbiter-dev/anichron/milestone/5).

## Requirements

- Docker with Docker Compose. PostgreSQL comes with the compose file.
- An amd64 or arm64 host. Intel QuickSync works on amd64 only.
- HTTPS, except on `localhost`: signing in and the installed app need a secure context, so put a reverse proxy with a certificate in front of it.

The [self-hosting guide](docs/self-hosting.md) covers the rest: configuration, storage, the first start, more users and the reverse proxy.

## Using it

- **Install it to the home screen.** Anichron is a progressive web app. Offline, it shows only a "Can't reach Anichron" screen: your memories need the server.
- **The story viewer is made for phones.** Swipe between memories and years, tap to skip, hold to pause. On a desktop, the arrow keys move through it.
- **English and German**, with Swiss spelling for Swiss German.
- **Light, dark or the system's theme.**

## Supported browsers

The web app supports the browsers that are [Baseline Widely available](https://web.dev/baseline), and looks right in each of them. The browserslist query in [`src/Anichron.UI/package.json`](src/Anichron.UI/package.json) resolves the versions ([ADR 0027](docs/adr/0027-the-ui-supports-baseline-widely-available.md)).

<!-- browser-support:start -->
| | Browser | Supported |
|---|---|---|
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/safari-ios/safari-ios_48x48.png" alt="" width="24" height="24"> | Safari on iOS | last 2 major versions |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/safari/safari_48x48.png" alt="" width="24" height="24"> | Safari | last 2 major versions |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/chrome/chrome_48x48.png" alt="" width="24" height="24"> | Chrome | last 2 versions |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/chrome/chrome_48x48.png" alt="" width="24" height="24"> | Chrome for Android | last 2 versions |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/firefox/firefox_48x48.png" alt="" width="24" height="24"> | Firefox | last 2 versions |
| <img src="https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src/edge/edge_48x48.png" alt="" width="24" height="24"> | Edge | last 2 versions |
<!-- browser-support:end -->

## Documentation

- [Self-hosting guide](docs/self-hosting.md)
- [Architecture](docs/architecture/) and [decisions](docs/adr/)
- [Development](docs/development.md): building the images and trying the latest build on a phone

## Contributing

Anichron is a solo project: bug reports are welcome, pull requests are not accepted. See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[AGPL-3.0](LICENSE)
