# A release promotes the image master published

Status: accepted (decided and designed on #1078)

## Decision

- A `v*.*.*` tag on a master commit adds version tags, by digest, to the multi-arch images master's CI published as `sha-<hash>`. `scripts/release.sh` does it in its own workflow (`.github/workflows/release.yml`). Nothing is built or tested at the tag.
- A pre-release gets only its exact version; a stable release also moves `X.Y`, `X` and `latest`.
- CI opens a draft GitHub release; the maintainer publishes it (`docs/releasing.md`).

## Why

- The released bytes are the ones `edge` ran and `CI gate` passed.
- `sha-<hash>` stays immutable, so a pinned image stays the one pinned.
- A release takes minutes, not a full CI run whose answer is known.

## Rejected

- **Rebuilding at the tag:** other bytes than those tested, and it overwrites `sha-<hash>`.
- **Rerunning the suite on the tag:** the tree already passed on master.
- **Retagging inside `ci.yml`:** a third event path through every job's condition.

## Consequences

- A tag on a commit without `sha-<hash>` fails. It is rerun once master's publish finishes, or moved to a master commit whose publish succeeded if that run was cancelled or failed.
- `release.sh` reads the `sha-` tag's length from `docker-publish`'s metadata step, so `ci.yml` alone sets it.
- An exact version, once pushed, never points elsewhere; the script refuses to move it.
