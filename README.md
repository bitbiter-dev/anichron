# Anichron

A self-hosted media flashback system. Crawls your a folder and surfaces your photos and videos as an Instagram Story-style "On This Day" experience.

## Status

[![CI](https://github.com/bitbiter-dev/anichron/actions/workflows/ci.yml/badge.svg?branch=master)](https://github.com/bitbiter-dev/anichron/actions/workflows/ci.yml)
[![Coverage](https://raw.githubusercontent.com/bitbiter-dev/anichron/badges/coverage.svg)](https://bitbiter-dev.github.io/anichron/coverage/)
[![Mutation](https://img.shields.io/endpoint?url=https%3A%2F%2Fraw.githubusercontent.com%2Fbitbiter-dev%2Fanichron%2Fbadges%2Fmutation.json)](https://bitbiter-dev.github.io/anichron/mutation/mutation-report.html)

Early development — Follow progress in [Issues](https://github.com/bitbiter-dev/anichron/issues) and [Milestones](https://github.com/bitbiter-dev/anichron/milestones).

## Highlights

- Daily flashbacks grouped by year.
- Live Photo support and burst grouping
- Supported formats: the list in [`MediaFormats`](src/Anichron.Worker/Ingestion/MediaFormats.cs)
- Star, like, or hide memories to personalise future flashbacks
- Monthly, seasonal, and yearly recap views
- Daily notifications with a deep link to today's memories
- Multi-user — each person keeps their own interaction state; family libraries supported
- GPU-accelerated transcoding (Intel QuickSync → NVENC → software fallback)
- No cloud dependency — your storage, your data — [AGPL-3.0](LICENSE)

## Get started

See the **[Self-Hosting guide](docs/self-hosting.md)** for prerequisites, quick start, and multi-user setup.

## Supported browsers

The web app supports the browsers that are [Baseline Widely available](https://web.dev/baseline), and looks right in each of them. The browserslist query in [`src/Anichron.UI/package.json`](src/Anichron.UI/package.json) resolves the versions ([ADR 0027](docs/adr/0027-the-ui-supports-baseline-widely-available.md)).

## Build the images

Run from the repository root; the build context is `src/`:

```bash
docker build -f src/Anichron.API/Dockerfile -t anichron-api:local src
docker build -f src/Anichron.Worker/Dockerfile -t anichron-worker:local src
```

To run them with `src/docker-compose.yml`, tag them as `ANICHRON_VERSION` in `src/.env.example` says.

## Try the latest build on a phone

`scripts/testbed.sh` runs the latest master build (the `edge` images) on a laptop, on a made-up library with memories every day and a feature day for every media case, and serves it to your own phone over HTTPS through Tailscale (`tools/media/README.md`).

## Documentation

The **[wiki](https://github.com/bitbiter-dev/anichron/wiki)** covers features, architecture, deployment decisions, and the release process.

## Contributing

Anichron is a solo project: bug reports are welcome, pull requests are not accepted. See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[AGPL-3.0](LICENSE)