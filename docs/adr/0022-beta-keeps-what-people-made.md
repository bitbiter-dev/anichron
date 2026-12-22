# Beta keeps what people made across every upgrade

Status: accepted (decided on #752)

## Decision

From `v1.0.0-beta.1` on, every upgrade keeps a data promise:

- **What people made survives with no manual step:** users, invites, storage configs, and asset interactions.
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

- Every migration's review asks which side of the line its data falls on.
- CI's `Upgrade` job migrates the newest release's database, filled with made data by that release's seed, and reads it back (`scripts/upgrade-check.sh`). It backs the review question up rather than replacing it, and the seed grows whenever the list of made data does.
- An upgrade may leave the Worker busy rebuilding for a while; that is the accepted cost of not backfilling derived data.
- Asset ids stay stable through a rebuild, so it reprocesses existing assets rather than crawling them in anew.
- Releases that touch configuration carry release notes, which `edge` builds never had. A database whose hosts still connect as its owner upgrades as `docs/self-hosting.md`, "Upgrade", says.
- An image refuses a database whose migration history holds a migration it does not know: a downgrade (`docs/self-hosting.md`, "Roll back"), or a database made before the baseline (`docs/development.md`, "The local database").
