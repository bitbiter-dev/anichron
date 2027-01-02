# Releasing

A release promotes the images master already built and tested; it never rebuilds them ([ADR 0030](adr/0030-a-release-promotes-the-image-master-published.md)). The image tags and what each phase means: the wiki's [Versioning and Releases](https://github.com/bitbiter-dev/anichron/wiki/Versioning-and-Releases).

## When a release comes

Which issues must be closed first: `docs/agents/triage-labels.md`, "Release labels".

- **`v1.0.0-alpha.1`** is a dry run of this path, a real pre-release that is not for use.
- **`v1.0.0-beta.1`** is the first release for real use.
- **Each further beta** (`beta.2`, …) is the maintainer's decision, with no schedule.
- **`v1.0.0`** also needs [ADR 0022](adr/0022-beta-keeps-what-people-made.md)'s conditions for 1.0.

After 1.0, the number says what an upgrade asks of a self-hoster. The wizard's version menu explains major, minor and patch (`ReleaseVersion.Next`).

## Prerequisites

`scripts/release-wizard.sh` checks these (`Prerequisites` in `src/Anichron.Tools/Releasing/`). Two are the maintainer's to do first:

- **The browser floor** ([ADR 0027](adr/0027-the-ui-supports-baseline-widely-available.md)): finished `ios-floor-simulator` reports on the commit being tagged, as `Floor` in `src/Anichron.Tools/HandsOn/` counts them. On a testbed running that commit, run `scripts/floor-simulator.sh`, then `scripts/hands-on.sh`, looking at every screen of its "Browser floor" area.
- **The hands-on checks**, for the first beta only: `scripts/hands-on.sh status <commit>` lists no blocking check on any device ("An outdated answer" in `tools/hands-on/README.md`). Nothing overrides it.

## Release

```bash
scripts/release-wizard.sh
```

Run it at a terminal, from an up-to-date checkout of master. It takes the maintainer from the version to the published release: the prerequisites, the testbed's scenarios on the published images (`tools/media/README.md`, "The testbed"), a look at the images in a throwaway stack, the signed tag, the release workflow and the upgrade note.

- **Answers and overrides** are kept in the release's own public issue, labelled `release-record`.
- **Stopping is safe.** The next run goes on with the open issue, and repeats the scenarios and the look only when the images' `sha-` tag no longer points to the ones that passed. Closing that issue gives the release up.
- **Scenarios that don't pass** can't be overridden: fix the cause and release the fix's commit.
- **Before beta.1**, merge the release prep PR (the README badge and `self-hosting.md`'s "No release exists yet" line) and release its merge commit.

CI's `Upgrade` job migrates the newest published release, drafts skipped (`scripts/upgrade-check.sh`).

## When the release workflow fails

The tag runs `.github/workflows/release.yml`, which runs `scripts/release.sh`: its header lists the checks and the tags each kind of version gets. Its log says what failed, and nothing is promoted before every check has passed.

- **Something outside failed** (GitHub, Docker Hub): rerun the job, then run the wizard again.
- **The commit can't be released:** close the release's issue, then release another commit with the wizard. When no image has the version yet, delete the tag first (`git push origin :refs/tags/<tag>`) to use the version again. Otherwise keep the tag: the version is used up, and the wizard offers the next one.

## Release keys

Only a key in `.github/release-signers` signs a release, and only after a touch ([ADR 0030](adr/0030-a-release-promotes-the-image-master-published.md)). The file's header gives the line's format; its key's `.pub` file stays in `~/.ssh`. Add or replace a key through a PR; it signs only commits that list it.

- **`hardware`:** a FIDO security key, `ssh-keygen -t ed25519-sk`.
- **`touch-id`:** a Mac's Secure Enclave. Make the key with `sc_auth create-ctk-identity -l anichron-release -k p-256-ne -t bio`, then write its files with `/usr/bin/ssh-keygen -w /usr/lib/ssh-keychain.dylib -K -N ""` in `~/.ssh`.
