# Self-Hosting Anichron

## Prerequisites

Docker and Docker Compose. The API and Worker images are published to Docker Hub on each stable release; set `DOCKERHUB_USERNAME=bitbiter-dev` in `.env` to pull them. To build from source instead, see the README's "Build the images" section.

## Configure

Copy `src/.env.example` to `src/.env` and fill in:

- `DOCKERHUB_USERNAME` — registry prefix for Docker images; `bitbiter-dev` for the official images.
- `DB_PW` — PostgreSQL password for `anichron_admin`.
- `BASE_PATH` — host path for persistent volumes (proxy cache and database).
- `JWT_SECRET` — random secret for signing access tokens; at least 32 bytes. Generate with `openssl rand -base64 32`.
- `TZ` — IANA time zone for the library (e.g. `Pacific/Auckland`). The API and all workers share it.
- `BOOTSTRAP_ADMIN_PASSWORD` — first admin's password. Validation rules are in `src/Anichron.API/Settings/AppDefaults.cs`.

## Storage

Mount each user's originals folder at `/data/originals/<user>`:ro, **at the same container path in the API and in that user's worker**. The left side depends on where the originals live on the host, e.g. on a Synology:

```
/volume1/homes/alice/Photos:/data/originals/alice:ro
```

Add one API mount line per user. See `src/docker-compose.yml` for the full template.

## First start

```bash
docker compose -f src/docker-compose.yml up
```

`anichron-migrate` runs once; it migrates the database and seeds the bootstrap admin (`admin` / `BOOTSTRAP_ADMIN_PASSWORD`). The API and Worker start after it completes. Open `http://localhost:8080` and sign in as `admin`.

## Multi-user

**Per-user workers** — one `anichron-worker` block per user, each with `WORKER__USER` (the user's email or username, who must already exist in the database), `WORKER__ROOTPATH` (must match the mount), and a mount for that user's folder only. Duplicate the worker block in `src/docker-compose.yml` for each user; the Worker creates the storage config on first start.

**All-user mode** — drop `WORKER__USER` and `WORKER__ROOTPATH` from the worker block, mount every user's folder, and add each user's storage config (the container path, e.g. `/data/originals/alice`) via `POST /api/v1/users/{userId}/storage-configs` after the user is registered.

## Reverse proxy

For X-Forwarded-For to be honoured, declare the proxy's address: `FORWARDEDHEADERS__KNOWNPROXIES=172.18.0.10` (single address) or `FORWARDEDHEADERS__KNOWNNETWORKS=172.18.0.0/16` (subnet). Rate limits partition by IP; without a declared proxy, every client behind it shares one bucket.

## Cross-origin access

When the UI is served from a different origin than the API, set `CORS__ALLOWEDORIGINS` to a comma-separated list of allowed origins. The refresh cookie becomes `SameSite=None` when any origin is set.

## Rate limits

Sensitive endpoints (login, registration, invite, password reset) are limited per IP. Override `RATELIMIT__SENSITIVEPERMITLIMIT` and `RATELIMIT__REFRESHPERMITLIMIT`; defaults are in `src/Anichron.API/Settings/AppDefaults.cs`.

## Admin password reset

```bash
docker compose run --rm -e ADMIN_RESET_PASSWORD=newpassword anichron-migrate
```

Pass `-e ADMIN_RESET_USERNAME=username` when several admins exist.
