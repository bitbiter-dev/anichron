# A release promotes the image master published

Status: accepted (decided and designed on #1078)

## Decision

- A `v*.*.*` tag on a master commit adds version tags, by digest, to the multi-arch images master's CI published as `sha-<hash>`. `scripts/release.sh` does it in its own workflow (`.github/workflows/release.yml`). Nothing is built or tested at the tag.
- A pre-release gets only its exact version; a stable release also moves `X.Y`, `X` and `latest`.
- CI opens a draft GitHub release; the maintainer publishes it (`docs/releasing.md`).
- The maintainer looks at the images in a throwaway stack before the tag, not after it (`scripts/release-stack.sh`).
- Only the maintainer can release: a ruleset lets only repository admins create, move or delete `v*` tags, and `release.sh` refuses a tag without the signature of a listed key that was touched (`scripts/release-signature.sh`).

## Why

- The released bytes are the ones `edge` ran and `CI gate` passed.
- `sha-<hash>` stays immutable, so a pinned image stays the one pinned.
- An exact version never moves, so a fault found after the tag costs a version.
- An agent on the maintainer's machine has their GitHub sign-in, but not their finger.
- A release takes minutes, not a full CI run whose answer is known.

## Rejected

- **Rebuilding at the tag:** other bytes than those tested, and it overwrites `sha-<hash>`.
- **Rerunning the suite on the tag:** the tree already passed on master.
- **Retagging inside `ci.yml`:** a third event path through every job's condition.
- **`git verify-tag` alone:** it accepts a security key's signature made without a touch, and a signed tag pushed under another name.
- **GitHub's `verified` mark:** it accepts any signing key on the account, and one can be added there without a touch.

## Consequences

- A tag on a commit without `sha-<hash>` fails. It is rerun once master's publish finishes, or moved to a master commit whose publish succeeded if that run was cancelled or failed.
- `release-images.sh` reads the `sha-` tag's length from `docker-publish`'s metadata step, so `ci.yml` alone sets it.
- `docker-publish` leaves a published `sha-<hash>` alone: a rerun or a manual push of its commit builds nothing and only points `edge` at it (`scripts/keep-published.sh`).
- An exact version, once pushed, never points elsewhere; the script refuses to move it.
- A lost key is replaced through a PR.
- **Accepted gap:** a tag runs the workflow and scripts of its own commit. An admin's unsigned `v*` tag on a master commit from before the check, or on a branch with an edited workflow, skips it.
- The Docker Hub token is a secret of the `docker-hub` environment, which only `master` and `v*` tags may use, so no other branch's workflow reaches it.
