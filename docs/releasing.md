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

## Release

```bash
scripts/release-wizard.sh
```

Run it at a terminal, from an up-to-date checkout of master. It takes the maintainer from the version to the published release: the prerequisites, a look at the images in a throwaway stack, the signed tag, the release workflow and the upgrade note.

- **Answers and overrides** are kept in the release's own public issue, labelled `release-record`.
- **Stopping is safe.** The next run goes on with the open issue. Closing that issue gives the release up.
- **Before beta.1**, merge the release prep PR (the README badge and `self-hosting.md`'s "No release exists yet" line) and release its merge commit.

CI's `Upgrade` job migrates the newest published release, drafts skipped (`scripts/upgrade-check.sh`).

## When the release workflow fails

The tag runs `.github/workflows/release.yml`, which runs `scripts/release.sh`: its header lists the checks and the tags each kind of version gets. Its log says what failed, and nothing is promoted before every check has passed.

- **Something outside failed** (GitHub, Docker Hub): rerun the job, then run the wizard again.
- **The commit can't be released:** delete the tag (`git push origin :refs/tags/<tag>`), close the release's issue, and release another commit with the wizard. A version whose images were already promoted is used up; take the next one.

## Release keys

Only a key in `.github/release-signers` signs a release, and only after a touch ([ADR 0030](adr/0030-a-release-promotes-the-image-master-published.md)). The file's header gives the line's format; its key's `.pub` file stays in `~/.ssh`. Add or replace a key through a PR.

- **`hardware`:** a FIDO security key, `ssh-keygen -t ed25519-sk`.
- **`touch-id`:** a Mac's Secure Enclave. Make the key with `sc_auth create-ctk-identity -l anichron-release -k p-256-ne -t bio`, then write its files with `/usr/bin/ssh-keygen -w /usr/lib/ssh-keychain.dylib -K -N ""` in `~/.ssh`.
