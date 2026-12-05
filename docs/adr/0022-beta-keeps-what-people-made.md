# Beta keeps what people made across every upgrade

Status: accepted (decided on #752)

## Decision

From `v1.0.0-beta.1` on, every upgrade keeps a data promise:

- **What people made survives with no manual step:** users, invites, storage configs, and asset interactions (likes, stars, hides, views).
- **Data derived from the files may be rebuilt instead,** by work the upgrade queues on its own, as long as nothing people made is lost and no one has to act. A rebuild keeps each asset's identity, because interactions hang on it.
- **A change to configuration or environment variables** ships an upgrade note in the release.

Before beta.1, a migration needs no backfill.

1.0 requires that every beta-to-beta upgrade kept the promise and that no data-loss or privacy bug is open, beside its feature set (`v1.0` label).

## Why

- **Beta means real use on a real library:** an upgrade that drops a like or a user loses work nobody can redo from the files.
- **Everything derived can be rebuilt from the files,** so guaranteeing it in place would cost backfills that a queued rebuild makes unnecessary.

## Rejected

- **Guaranteeing derived data in place:** a backfill for each change of derived data, with nothing gained over a rebuild.
- **No promise until 1.0:** a beta whose upgrades may lose data is not one anybody can use for real.

## Consequences

- A migration that changes what people made carries the existing rows forward.
- A migration that changes derived data either carries it forward or queues the work that rebuilds it.
- A release with a configuration change says what to change in its notes.
