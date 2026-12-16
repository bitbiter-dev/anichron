# Self-Hosting Anichron

## Prerequisites

Docker and Docker Compose. No release exists yet, so run the `edge` images, the latest build of `master`; from `v1.0.0-beta.1` on, Docker Hub gets one image per release. To build from source instead: `docs/development.md`, "Build the images".

## Configure

Copy `src/.env.example` to `src/.env` and fill it in as its comments say. `ANICHRON_VERSION` picks the release you run.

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

`anichron-migrate` runs once; it migrates the database and seeds the bootstrap admin `admin` with a temporary password, which it prints in its log (`docker compose -f src/docker-compose.yml logs anichron-migrate`). The API and Worker start after it completes. Open `http://localhost:8080`, sign in as `admin` with that password and choose your own.

## Multi-user

**Users** — an admin creates each user under Admin → People → Add a person. A user must exist before a worker or storage config names them.

**Per-user workers** — one `anichron-worker` block per user, each with `WORKER__USER` (the user's email or username), `WORKER__ROOTPATH` (must match the mount), and a mount for that user's folder only. Duplicate the worker block in `src/docker-compose.yml` for each user; the Worker creates the storage config on first start.

**All-user mode** — drop `WORKER__USER` and `WORKER__ROOTPATH` from the worker block, mount every user's folder, and add each user's storage config (the container path, e.g. `/data/originals/alice`) with Add folder on that user's Admin screen (`POST /api/v1/admin/storage-configs`).

## Reverse proxy

Anichron needs HTTPS everywhere but on `localhost`: the refresh cookie is `Secure`, and Web Locks and the service worker exist only in a secure context. Reached over plain HTTP from another device, signing in fails. Put a reverse proxy with a certificate in front of the API.

Rate limits partition by client IP, so declare the proxy in `FORWARDEDHEADERS__KNOWNPROXIES`; without it, every client behind the proxy shares one bucket.

- Trust only the proxy's own address, pinned with `ipv4_address` on the compose network, never a Docker bridge subnet: a client reaching a published port arrives from the bridge, and its forged `X-Forwarded-For` would be honoured.
- Once a proxy fronts the API, remove the API's `ports` mapping, so the proxy is the only way in.

## Cross-origin access

When the UI is served from a different origin than the API, set `CORS__ALLOWEDORIGINS` to a comma-separated list of allowed origins. The refresh cookie becomes `SameSite=None` when any origin is set.

## Rate limits

Login, refresh and other sensitive endpoints are limited per IP: the callers of `RequireRateLimit` in `src/Anichron.API/Endpoints/`. Override `RATELIMIT__SENSITIVEPERMITLIMIT` and `RATELIMIT__REFRESHPERMITLIMIT`; the defaults are in `src/Anichron.API/Settings/AppDefaults.cs`.

## Admin password reset

```bash
docker compose -f src/docker-compose.yml run --rm -e ADMIN_RESET=true anichron-migrate
```

It prints a new temporary password, ends every session of the admin and clears the wrong sign-in tries of their username and email. Pass `-e ADMIN_RESET_USERNAME=username` when several admins exist. Never set `ADMIN_RESET` in the compose file: `anichron-migrate` runs on every start.
