# Development

Setting up, building, testing and landing work: `CLAUDE.md`. This page covers what a developer runs by hand.

## Build the images

Run from the repository root; the build context is `src/`:

```bash
docker build -f src/Anichron.API/Dockerfile -t anichron-api:local src
docker build -f src/Anichron.Worker/Dockerfile -t anichron-worker:local src
```

To run them with `src/docker-compose.yml`, tag them as `ANICHRON_VERSION` in `src/.env.example` says.

The Worker runs only on Linux, and refuses to start elsewhere (`LinuxOnly`): it opens originals through Linux's file calls (`Files/`). On another system, run its image.

## The local database

`src/docker-compose.yml` keeps the database in the `postgres_data` volume.

- **Roles:** `anichron_admin` owns it. The API and Worker connect as `anichron_app`, which `migrate` makes from `POSTGRES_RUNTIME__USER` and `__PASSWORD` (or `__PASSWORD_FILE`) and refuses to run without.
- **`dotnet run`:** `migrate` takes the owner as `POSTGRES_CONNECTION__*` and the runtime role as `POSTGRES_RUNTIME__*`; the API and Worker take the runtime role as `POSTGRES_CONNECTION__*`.

`migrate` refuses a database whose history holds a migration the image does not know (`UnknownMigrationsException`): one made before the baseline migration, or by a newer image. A newer image's database has a way back that keeps it (`docs/self-hosting.md`, "Roll back"). Reset one made before the baseline, losing its data:

- **Compose:** `docker compose -f src/docker-compose.yml down -v`
- **The testbed:** `scripts/testbed.sh reset`

## Try the latest build on a phone

`scripts/testbed.sh` runs the latest master build (the `edge` images) on a laptop, on a made-up library with memories every day and a feature day for every media case, and serves it to your own phone over HTTPS through Tailscale (`tools/media/README.md`).

## The README

- The screenshots: `scripts/readme-screenshots.sh` regenerates them from the showcase library (`tools/media/showcase/`); its header says how.
- The browser support table: `scripts/browser-support.sh` writes it from the UI's `browserslist`, and Renovate runs it after each UI dependency update; its header says what `--check` compares.
