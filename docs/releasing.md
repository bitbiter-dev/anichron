# Releasing

A release promotes the images master already built and tested; it never rebuilds them ([ADR 0030](adr/0030-a-release-promotes-the-image-master-published.md)). The image tags and what each phase means: the wiki's [Versioning and Releases](https://github.com/bitbiter-dev/anichron/wiki/Versioning-and-Releases).

## When a release comes

- **`v1.0.0-alpha.1`** is a dry run of this path, a real pre-release that is not for use.
- **`v1.0.0-beta.1`** comes when every `alpha` issue is closed.
- **Each further beta** (`beta.2`, …) is the maintainer's decision, with no schedule.
- **`v1.0.0`** comes when the wiki's phase table says beta ends.

After 1.0, the number says what an upgrade asks of a self-hoster:

- **Major:** an upgrade needs manual action, a configuration change or a break in [ADR 0022](adr/0022-beta-keeps-what-people-made.md)'s data promise.
- **Minor:** new features.
- **Patch:** fixes only.

## Prerequisites

- The phase's gate is closed (above).
- Before beta.1, the release prep PR is merged: it changes the README badge and `self-hosting.md`'s "No release exists yet" line, and its merge commit is the one tagged. Alpha.1 has none.
- Master's CI run for the commit is green, and its `docker-publish` legs published `sha-<hash>` for every image.

## Tag

```bash
git fetch origin
git tag v1.0.0-beta.1 origin/master
git push origin v1.0.0-beta.1
```

The tag runs `.github/workflows/release.yml`, which runs `scripts/release.sh`: its header lists the checks, the tags each kind of version gets, and its exit codes. It takes minutes and runs no tests.

When it fails, its one log line says what to do:

- **Master's publish hasn't finished:** rerun the job once it has.
- **Master's run was cancelled or failed:** move the tag to a master commit whose publish succeeded (`git push origin :refs/tags/<tag>`, then tag again).
- **An exact version already points elsewhere:** that version is spent; tag the next one.

A rerun is safe: tags already on the same digest and an existing release are accepted.

## Finish the draft

The job opens a draft GitHub release with generated notes, a pre-release for `-LABEL.N`.

1. When configuration or environment variables changed since the previous release, add the upgrade note ADR 0022 asks for.
2. For alpha.1, say it is a dry run of the release path and not for use, and point to `edge` until beta.1.
3. Publish it.

CI's `Upgrade` job migrates the newest published release, drafts skipped (`scripts/upgrade-check.sh`). Until alpha.1 is published it passes with a "no release yet" notice.

## Stack check

Run the release once by hand, as a self-hoster would:

1. Follow `docs/self-hosting.md` with `ANICHRON_VERSION` in `src/.env` set to the version without its `v`.
2. Pull and start the stack: `anichron-migrate` completes, and the API and Worker start healthy.
3. Record the result on the release's PR or issue.
