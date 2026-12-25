# The hosts run with only the privilege they use

Status: accepted (decided on #1187)

## Decision

- **The API and Worker connect as a runtime role, not the owner.** `anichron-migrate` makes it after every migration, from `POSTGRES_RUNTIME__*`, with only `LOGIN` and DML on the tables (`RuntimeRole`). Only `migrate` connects as the owner, which keeps the schema.
- **`migrate` refuses without the runtime role's settings,** exiting 1 and naming the setting, on every setup, development and tests included. It refuses the user it connects as too, and an existing role that is a superuser or owns anything.
- **The API, `migrate` and the Worker drop every capability and set `no-new-privileges`** in every compose file (`scripts/compose-guard.sh`).
- **The Worker runs as the base image's `APP_UID` by default.** The final stage of its Dockerfile pins the uid: the build fails on a base image with another.
- **The operator may set another uid for the Worker,** as `WORKER_RUN_AS`, which compose passes as `user:`. One uid serves the whole installation. The Worker refuses to start as uid 0 (`NotRoot`). The API opens no original and keeps its image's uid.
- **The Worker's user owns `/data/proxies`.** Only a Worker denied the write there stops at start. No host starts as root to fix the owner: the operator gives the folder to that user (`docs/self-hosting.md`, "Storage").
- **A storage root the Worker's uid is refused fails its crawl,** never the Worker's start (`FileIngestionPipeline`).
- **The database passwords reach the containers as compose secrets,** files under `/run/secrets/`, from `src/.env`.

## Why

- A code-execution bug in a host parsing user files, or answering requests, must not reach every tenant's data, the schema, or a shell on the database (`COPY … PROGRAM`).
- A missing grant shows up wherever the role is configured, so the setup that fails is the developer's, not a self-hoster's after an upgrade.
- A storage server may decide access by uid, so the image's uid cannot fit every installation. Granting it access on the server stays possible.
- All Workers write one proxy folder, and two people's proxies can share a hash folder, so they run as one uid.
- One refused folder must not stop a Worker that serves other people.
- A root container that fixes the owner would run as root on every start, which is what the Worker's user exists to avoid.

## Rejected

- **Making the role in an EF migration:** a migration knows no password or name, roles belong to the cluster that every test database shares, and a shipped migration is frozen (ADR 0022).
- **Making it in the database image's init scripts:** they run only on an empty data folder, so an existing database never gets the role.
- **Falling back to the owner when the runtime settings are missing:** a missing grant would then surface only where the runtime role happens to be set.
- **A root entrypoint that drops privileges:** the image would still start as root.
- **uid 1000 as the default:** it is often a real person's account, whose access the Worker would get unasked.

## Consequences

- The pinned uid owns the proxies wherever `WORKER_RUN_AS` is empty; changing it makes those installations change their owner again, as a change of `WORKER_RUN_AS` does.
- The Worker's image must work as a uid it does not know (`scripts/worker-user-check.sh`, in CI).
- An upgrade from a release whose hosts connected as the owner needs the new compose file and `src/.env` entries before it starts (`docs/self-hosting.md`, "Upgrade"), and going back past it needs the old ones ("Roll back").
- A restore leaves the dump's grants out (`--no-privileges`); `migrate` grants again.
- Isolating one Worker from another is not decided here (#1191).
