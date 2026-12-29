# Self-Hosting Anichron

## Prerequisites

Docker and Docker Compose 2.24.4 or later. No release exists yet, so run the `edge` images, the latest build of `master`; from `v1.0.0-beta.1` on, Docker Hub gets one image per release. To build from source instead: `docs/development.md`, "Build the images".

## Configure

Copy `src/.env.example` to `src/.env` and fill it in as its comments say. `ANICHRON_VERSION` picks the release you run.

The compose file passes both database passwords as secrets, files under `/run/secrets/`, never as environment variables. `DB_PW` is the owner's, `anichron_admin`, which only the database and `anichron-migrate` get. `DB_RUNTIME_PW` is `anichron_app`'s: `anichron-migrate` makes that role on every start, with DML on the tables and no right to change the schema, and the API and Workers connect as it.

## Storage

Mount each user's originals folder at `/data/originals/<user>`:ro, **at the same container path in the API and in that user's worker**. The left side depends on where the originals live on the host, e.g. on a Synology:

```
/volume1/homes/alice/Photos:/data/originals/alice:ro
```

Add one API mount line per user. See `src/docker-compose.yml` for the full template.

The Worker reaches an Intel GPU through its render node: set `RENDER_GID` in `src/.env` to that node's group (`stat -c %g /dev/dri/renderD128`). Without an Intel GPU, remove the Worker's `devices` and `group_add` blocks.

The Worker runs as its image's own user unless `WORKER_RUN_AS` is set, and never as root. That user must be able to list and read every person's originals. The crawl of a folder it may not read fails, and the work queue names the folder and the uid.

A storage server may refuse a uid whatever the mode bits say, so `ls -l` on the host may not show the refusal. Either:

- **Run the Worker as a user who may read them:** set `WORKER_RUN_AS` in `src/.env` to a `uid:gid` pair, such as `1026:100` (`stat -c %u:%g <file>` shows a file's owner). Give both: a uid alone runs with group 0. Every Worker block of your compose file needs the `user:` and `WORKER_RUN_AS` lines of `src/docker-compose.yml`.
- **Grant access on the storage server** to the uid the work queue names.

One uid serves the whole installation, however many Workers it has, because they share one proxy folder. It must be able to read every person's folder.

The proxy folder (the host side of the `/data/proxies` mount) must belong to the user the Worker runs as. Once `src/docker-compose.yml` and `src/.env` are filled in, and before the first start, give it the folder, which Docker creates when it is missing. After a change of `WORKER_RUN_AS`, stop every Worker, run the same command, then start again:

<!-- upgrade-check: own-proxies -->
```bash
docker compose -f src/docker-compose.yml run --rm --no-deps --user root --cap-add CHOWN --cap-add DAC_READ_SEARCH \
  --entrypoint sh anichron-worker -c 'chown -R "${WORKER_RUN_AS:-$APP_UID:$APP_UID}" /data/proxies'
```

A Worker that cannot write there stops at start, naming the folder and the uid it must belong to. A disk with no space left, or over its quota, only gets a warning: the Worker starts, so that deleting proxies can free space.

## Proxy disk

The proxy folder holds the proxies, the smaller copies Anichron makes to show each photo and video. Plan for about 1.5 MB per photo, 2.5 MB per Live Photo and 1 GB per hour of video.

A full disk stops more than the proxies. The database's `postgres_data` volume lives under Docker's data root, often on the same disk; once that disk is full, PostgreSQL first fails its writes, then stops, and the API answers `503`. Keep the two apart: put the proxy folder on another disk, or on its own partition or quota.

The Worker leaves a reserve free on the proxy disk: `WORKER__PROXYRESERVEGIGABYTES`, in gigabytes of 10⁹ bytes; its default is in `src/docker-compose.yml`. With no more free than that, the disk is short of space: new and changed files wait, as does a video whose proxy is not expected to fit. Moved, missing and restored files are handled as always.

A waiting file is no failure and gets no retry delay: the first crawl after space is freed takes it in, scheduled or queued. Until then an edited photo shows its old version. Compact previews wait too. The crawl's card in the work queue warns how many wait, and the Worker logs one line per crawl and per compact-preview run.

While the disk is short of space for a running Worker, the Admin page and the work queue's Workers section warn how much is free. An uptime monitor can read it too: `GET /api/v1/healthz` then reports `proxyStorage` as `degraded`. It still answers `200`, so the monitor must read the body, not the status code.

Both need a running Worker, which measures the disk against its own reserve, and neither sees a quota. Nor do they show a video that does not fit above the reserve while the disk still has more free: it waits at every crawl. Only the crawl's card counts the files that wait for either.

When the proxy disk fills, the fix is a bigger disk. Removing a folder or a user does not free the space of its proxies by itself: they stay on disk until an admin deletes them through a proxy sweep, which only the admin API offers (`docs/architecture/work-queue.md`, "Proxy sweeps").

## Memory

Each Worker handles up to `WORKER__MAXCONCURRENTFILES` files at once, and of their photos decodes as many together as fit in its picture memory: `WORKER__PICTUREMEMORYGIGABYTES`, in gigabytes of 10⁹ bytes. Both defaults are in `src/docker-compose.yml`. A photo that needs more than all of it is decoded alone, never refused.

Lower the picture memory on a host with little memory, or with several Workers: each has its own, so they add up. It counts an estimate of what decoding takes, not the Worker's whole memory, so leave room beside it.

## Logs

Each container keeps its own logs, up to the size the compose file's `x-logging` sets, so each per-user Worker adds a share of its own. `docker compose -f src/docker-compose.yml logs` reads them.

## First start

```bash
docker compose -f src/docker-compose.yml up
```

`anichron-migrate` runs once; it migrates the database and seeds the bootstrap admin `admin` with a temporary password, which it prints in its log (`docker compose -f src/docker-compose.yml logs anichron-migrate`). The API and Worker start after it completes. Open `http://localhost:8080`, sign in as `admin` with that password and choose your own.

The compose file publishes the API on the host's loopback only, never in plain HTTP on the network. Until a reverse proxy fronts it, reach it from another device through an SSH tunnel: `ssh -L 8080:localhost:8080 <host>`, then open `http://localhost:8080` there.

## Multi-user

**Users** — an admin creates each user under Admin → People → Add a person. A user must exist before a worker or storage config names them. An admin can reach any library (`docs/adr/0033-the-admin-is-trusted-and-the-admin-role-reads-no-media.md`): make someone an admin only if you'd trust them with the NAS.

**Per-user workers** — one `anichron-worker` block per user, each with `WORKER__USER` (the user's email or username), `WORKER__ROOTPATH` (must match the mount), and a mount for that user's folder only. Duplicate the worker block in `src/docker-compose.yml` for each user; the Worker creates the storage config on first start.

**All-user mode** — drop `WORKER__USER` and `WORKER__ROOTPATH` from the worker block, mount every user's folder, and add each user's storage config (the container path, e.g. `/data/originals/alice`) with Add folder on that user's Admin screen (`POST /api/v1/admin/storage-configs`).

## Reverse proxy

Anichron needs HTTPS everywhere but on `localhost`: the refresh cookie is `Secure`, and Web Locks and the service worker exist only in a secure context. Reached over plain HTTP from another device, signing in fails. Put a reverse proxy with a certificate in front of the API.

Rate limits partition by client IP (an IPv6 client by its /64), so declare the proxy in `FORWARDEDHEADERS__KNOWNPROXIES`; without it, every client behind the proxy shares one bucket, and the API logs one warning naming the proxy's address and the setting.

The API sends `Strict-Transport-Security` with a `max-age` of one year on every HTTPS response, HTTPS being what the trusted proxy's `X-Forwarded-Proto` says. It leaves out `includeSubDomains` and `preload`, which would bind your other subdomains to HTTPS. The proxy adds no header of its own; the value is in `src/Anichron.API/Infrastructure/SecurityHeaders.cs`.

- Trust only the proxy's own address, pinned with `ipv4_address` on the compose network, never a Docker bridge subnet: a client reaching a published port arrives from the bridge, and its forged `X-Forwarded-For` would be honoured.
- Once a proxy fronts the API, remove the API's `ports` mapping, so the proxy is the only way in.

## Cross-origin access

When the UI is served from a different origin than the API, set `CORS__ALLOWEDORIGINS` to a comma-separated list of allowed origins.

- The origin must be on the same site as the API: `ui.example.com` with `api.example.com`, or another port of `localhost`. A UI on another registrable domain is not supported.
- Why: the cookies are always `SameSite=Strict`, and `/api` answers `Cross-Origin-Resource-Policy: same-site`, so another site can neither send the cookies nor read a proxy to learn which assets a user owns.
- `/api` refuses a request from another site's page with `403` before the rate limits, so such a page cannot use up the rate limit of a visitor's IP address: `Sec-Fetch-Site: cross-site`, or `same-site` with an `Origin` not in the list. One without `Origin`, such as an `<img>` or `<video>` load, passes (`RequestRefusals.cs`).

## Rate limits

Login, refresh, other sensitive endpoints and purges are limited per IP, an IPv6 client per /64 prefix: the callers of `RequireRateLimit` in `src/Anichron.API/Endpoints/`. Password hashes run a few at a time, with a bounded queue (`AppDefaults.Argon2`); past it, the API answers `503` with `Retry-After`. Override `RATELIMIT__SENSITIVEPERMITLIMIT` and `RATELIMIT__REFRESHPERMITLIMIT`; the purge limit is fixed. The defaults are in `src/Anichron.API/Settings/AppDefaults.cs`.

## Breached passwords

A new password is checked against the Pwned Passwords range API; only the first five hex digits of its SHA-1 leave the server, and nothing logs them.

- When the service can't be reached within its timeout (`AppDefaults.Pwned`), the check passes and the API logs a warning (`PwnedPasswordClient`).
- Accepted: a server without internet access would otherwise refuse every new password, and with it sign-up and password changes.

## Admin password reset

```bash
docker compose -f src/docker-compose.yml run --rm -e ADMIN_RESET=true anichron-migrate
```

It prints a new temporary password, ends every session of the admin, enables them and clears the sign-in tries of their username and email.

- Pass `-e ADMIN_RESET_USERNAME=username` when several admins exist, or to make that user an admin, for example when no admin is left.
- No admin left is possible: two admins can demote, disable or delete each other at the same moment. Only a change to yourself is refused, so this reset is the way back.

Never set `ADMIN_RESET` in the compose file: `anichron-migrate` runs on every start.

## Back up

Anichron keeps its state in the database and the proxy folder. The originals are your own files, mounted read-only; back them up as you already do, not through Anichron. Keep a copy of `src/.env` and your compose file too.

1. Dump the database while the stack runs:

   <!-- upgrade-check: dump -->
   ```bash
   docker compose -f src/docker-compose.yml exec -T anichron-db \
     sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Fc' > anichron.dump
   ```

2. Then copy the proxy folder: the host side of the `/data/proxies` mount in `src/docker-compose.yml`. Copy it right after the dump, never before: a proxy the dump doesn't know is only an orphan, but a row the copy lacks is a picture that never shows. For a copy that matches the dump exactly, stop the Workers for both steps.

## What can be lost

- **Lost for good without the dump:** everything people made (`docs/adr/0022-beta-keeps-what-people-made.md`, "Decision") and every setting an admin or user chose. Users and configs made anew crawl the same files in as new assets, with new ids, so no like finds its picture again.
- **Lost for good without the proxy copy:** the thumbnails and previews of every asset the database already knows. The Worker makes proxies only for new or changed content, never for a known file whose proxy is gone.
- **Carried by the dump:** the metadata and bursts of every asset it knows, which the Worker never reads again from an unchanged file.
- **Rebuilt from the originals:** files added since the dump are crawled in with their metadata, proxies and bursts; files gone since are soft-deleted. A proxy the dump doesn't name is an orphan, which a proxy sweep reports (`docs/architecture/work-queue.md`, "Proxy sweeps").

## Restore

Restore into a fresh stack, with the same `src/.env` and compose file. Get one either way, with the dump at hand:

- **Remove the database:** this deletes the `postgres_data` volume and everything in it.

  <!-- upgrade-check: remove-database -->
  ```bash
  docker compose -f src/docker-compose.yml down -v
  ```

- **Start a new project:** this removes the containers and, without `-v`, keeps the old database in its volume. Then add `COMPOSE_PROJECT_NAME=<name>` to `src/.env`, so every later compose command works on the new project. The proxy copy still goes back over the same host folder.

  <!-- upgrade-check: keep-database -->
  ```bash
  docker compose -f src/docker-compose.yml down
  ```

1. Put the proxy copy back at the host side of the `/data/proxies` mount.
2. Start only the database, so `anichron-migrate` doesn't seed an admin into the empty one:

   <!-- upgrade-check: start-database -->
   ```bash
   docker compose -f src/docker-compose.yml up -d --wait anichron-db
   ```

3. Load the dump:

   <!-- upgrade-check: load-dump -->
   ```bash
   docker compose -f src/docker-compose.yml exec -T anichron-db \
     sh -c 'pg_restore -U "$POSTGRES_USER" -d "$POSTGRES_DB" --exit-on-error --no-privileges' < anichron.dump
   ```

   `--no-privileges` leaves out the grants to `anichron_app`, a role the fresh cluster doesn't have yet; `anichron-migrate` makes it and grants again.

4. Start the rest:

   <!-- upgrade-check: start-rest -->
   ```bash
   docker compose -f src/docker-compose.yml up -d
   ```

`anichron-migrate` applies the migrations the dump predates and creates no admin, since users exist. The Worker then takes up the work queue where the dump left it, overdue work first (`docs/architecture/work-queue.md`, "Lifecycle").

CI runs the commands marked `upgrade-check` on this page, each where its section applies (`scripts/upgrade-check.sh`, `scripts/worker-user-check.sh`).

## Upgrade

1. Read the release's notes: a release that changes configuration or environment variables says what to change. From `v1.0.0-beta.1` on, upgrades keep what people made (`docs/adr/0022-beta-keeps-what-people-made.md`).
2. Back up, as above.
3. Set `ANICHRON_VERSION` in `src/.env` to the new release, then pull and start:

   ```bash
   docker compose -f src/docker-compose.yml pull
   ```

   <!-- upgrade-check: start -->
   ```bash
   docker compose -f src/docker-compose.yml up -d
   ```

`anichron-migrate` migrates the database before the API and Worker start. To go back to the release you left: "Roll back".

### From a release before `anichron_app`

A database whose API and Worker still connect as `anichron_admin`, and a proxy folder a root Worker filled, need these steps before the new release's first start:

1. Take the new release's `src/docker-compose.yml`, with your mounts and settings carried over, and add `DB_RUNTIME_PW` and `RENDER_GID` to `src/.env` (`src/.env.example`).
2. Set `ANICHRON_VERSION` to the new release and stop the old API and Worker: `docker compose -f src/docker-compose.yml stop anichron-api anichron-worker`.
3. Give the proxy folder to the Worker's user, with the command in "Storage".

Then start as above. `anichron-migrate` makes `anichron_app` on its first run; the tables stay owned by `anichron_admin`, which keeps them as migrate's. Without the runtime settings, `anichron-migrate` refuses to start, naming the setting. It also refuses a `POSTGRES_RUNTIME__USER` that is already a superuser or owns anything, before it migrates.

## Roll back

`anichron-migrate` refuses a database that a newer release migrated, naming the migrations it does not know, and the API and Worker never start. The refusal changes nothing in the database. Get back either way:

- **Run the newer release again:** set `ANICHRON_VERSION` in `src/.env` back to the release that migrated the database, then pull and start as in "Upgrade".
- **Stay on the older release:** restore the dump taken before the upgrade into a fresh stack ("Restore"), with `ANICHRON_VERSION` set to the older release. What people made since the upgrade is lost: the dump predates it.

Going back to a release before `anichron_app` also takes that release's `src/docker-compose.yml` and `src/.env`: its `anichron-migrate` makes no runtime role, so the newer file's API and Worker could not connect.

A database made before the baseline migration has no dump an image can load: reset it (`docs/development.md`, "The local database").
