# The hosts run with only the privilege they use

Status: accepted (decided on #1187)

## Decision

- **The API and Worker connect as a runtime role, not the owner.** `anichron-migrate` makes it after every migration, from `POSTGRES_RUNTIME__*`, with only `LOGIN` and DML on the tables (`RuntimeRole`). Only `migrate` connects as the owner, which keeps the schema.
- **`migrate` refuses without the runtime role's settings,** exiting 1 and naming the setting, on every setup, development and tests included. It refuses the user it connects as too, and an existing role that is a superuser or owns anything.
- **The Worker runs as the base image's `APP_UID`,** which owns `/data/proxies`. The final stage of its Dockerfile pins the uid: the build fails on a base image with another. Only a Worker denied the write there stops at start. No host starts as root to fix the owner: the operator gives the folder to that user once (`docs/self-hosting.md`, "Storage").
- **The database passwords reach the containers as compose secrets,** files under `/run/secrets/`, from `src/.env`.

## Why

- A code-execution bug in a host parsing user files, or answering requests, must not reach every tenant's data, the schema, or a shell on the database (`COPY … PROGRAM`).
- A missing grant shows up wherever the role is configured, so the setup that fails is the developer's, not a self-hoster's after an upgrade.
- A root container that fixes the owner would run as root on every start, which is what the Worker's user exists to avoid.

## Rejected

- **Making the role in an EF migration:** a migration knows no password or name, roles belong to the cluster that every test database shares, and a shipped migration is frozen (ADR 0022).
- **Making it in the database image's init scripts:** they run only on an empty data folder, so an existing database never gets the role.
- **Falling back to the owner when the runtime settings are missing:** a missing grant would then surface only where the runtime role happens to be set.
- **A root entrypoint that drops privileges, or a per-installation `user:`:** the image would still start as root, or run as a uid it does not know.

## Consequences

- The pinned uid owns every installation's proxies; changing it makes every installation change their owner again.
- An upgrade from a release whose hosts connected as the owner needs the new compose file and `src/.env` entries before it starts (`docs/self-hosting.md`, "Upgrade"), and going back past it needs the old ones ("Roll back").
- A restore leaves the dump's grants out (`--no-privileges`); `migrate` grants again.
- Isolating one Worker from another is not decided here (#1191).
