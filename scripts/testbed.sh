#!/usr/bin/env bash
# Usage: scripts/testbed.sh [reset | reload | pull | crawl | down | fast | normal | status
#                            | phone | logs <since> <until> | expire-session <user>
#                            | unlock | due <kind> | baseline | scratch | hide <user> <count>
#                            | age-hides <user> <days> | unsee <user> | unvisit <user>
#                            | default-settings <user> | outage <seconds> | outage-end
#                            | nas <dir> | count <user> | stage-video <user>
#                            | cases | arities [command]... | <scenario>]
#
# The device compose (src/docker-compose.device.yml) on a made-up library,
# ready to use (tools/media/README.md). A plain run skips each step already
# done:
#   1. creates testbed/.env once: a random JWT secret and the host's TZ;
#   2. pulls the edge images (the Worker and the database only when
#      DEVICE_API_IMAGE names another API image);
#   3. builds the generator image (tools/media/Dockerfile);
#   4. generates the library when testbed/.stamp differs from the generator,
#      in place, making only the files whose recipe or bytes changed since
#      testbed/.recipes.json, and rewrites testbed/CHECKLIST.md every run;
#   5. starts the containers; when anichron-migrate fails, stops with the end
#      of its log and the way out, `reset` (never run for you: it deletes data);
#   6. changes the bootstrap admin's passphrase from the temporary one that
#      anichron-migrate logged (scripts/migrate-passphrase.sh), creates mira
#      and alice with their storage configs, and gives them the passphrases
#      below;
#   7. runs `tailscale serve` when Tailscale is installed;
#   8. prints the URL (and its QR code when qrencode is installed), the logins
#      and the checklist.
# While testbed/.env holds NAS_DIR, compose adds the NAS override and step 6
# runs nora's step (below); `reload` and `reset` run it too.
# A plain run leaves the folder of every scenario that has run as it is (listed
# in testbed/.scenarios) and prunes every other file under mira/ and alice/
# that no case writes. `reset` wipes the database and the proxies, takes back
# every scenario's changes and regenerates the library as new, then does a
# plain run. `reload` pulls the images, restarts the containers on them and
# sets up the users, keeping the database and the library. `pull` only pulls
# them and prints {api, worker}, each {image, revision} of the image pulled
# (api null when it isn't pulled). `reload` and `pull` leave the API image as
# it is when DEVICE_API_IMAGE, or else the running API container, names
# another one than edge. A scenario starts over from its Before state (its
# folder, and the memories it hides or stars), changes the library on disk,
# runs mira's crawl at once and prints where to look; one that acts on another
# scenario's folder continues from it. `crawl` only runs the crawl. Either queues it as the admin and waits up
# to crawl_deadline for it. `down` stops the containers, keeping the database
# and the library, and ends `tailscale serve`. DEVICE_PORT moves the API's
# loopback port (default 8090). `phone`, on a running testbed, does steps 7 and 8
# again for the port the API runs on, then fails when the URL's health check
# doesn't answer this machine; it doesn't tell whether the phone is on the tailnet.
#
# A branch run: an API image other than edge's, from DEVICE_API_IMAGE or the
# running API. It runs on throwaway state (src/docker-compose.device.yml):
# edge's database and proxies never see it. A new one ends every container and
# starts on an empty database and proxies, then sets up the users as on a fresh
# testbed. A plain run or `reload` on the image it runs, `fast` and `normal`
# keep its database; `down`, a run on edge or on another image end it. With
# nothing running (after a restart), only DEVICE_API_IMAGE names the branch.
#
# Time controls, on a running testbed:
#   fast     writes testbed/knobs.env (fast_knobs below) and recreates only the
#            API and Worker, on the image and port the API runs on now; phones
#            stay signed in. The knobs stay until `normal` or `reset`.
#   normal   deletes testbed/knobs.env and recreates the API and Worker the same way.
#   status   prints {build, knobs}: each running container's image and revision
#            label, and as an object the fast_knobs either container's
#            environment sets ({} in normal mode).
#   logs <since> <until>   prints the API's and Worker's logs between the two UTC
#                          times (YYYY-MM-DDTHH:MM:SSZ), both included.
#   expire-session <user>  moves the user's live refresh tokens' expiry into the past.
#   unlock                 clears every typed name's wrong sign-in tries and cooldown.
#   due <kind>             backdates the periodic kind's finished items by its
#                          interval, then waits up to due_tries polls for the
#                          Worker's scheduler to queue it, and fails if it does not.
#
# Known states, on a running testbed, keeping every device signed in:
#   baseline                 ends an outage, returns to normal mode, undoes every
#                            scenario, unhides mira's and alice's memories, runs
#                            unlock, unsee, unvisit and default-settings, and sets
#                            the passphrases below where sign-in fails.
#   scratch                  deletes the user scratch, once no work runs on it, and
#                            leaves testbed/scratch an empty folder.
#   hide <user> <count>      hides that many of the user's shown memories, now, from
#                            outside features/.
#   age-hides <user> <days>  moves the user's hides that many days back.
#   unsee <user>             marks every day unseen.
#   unvisit <user>           forgets the visits of the library's lists.
#   default-settings <user>  puts the user's settings back to a new user's.
#   outage <seconds>         stops the API and returns; the API starts again after
#                            the seconds, or at `outage-end`. Another `outage`
#                            starts the time again.
#   outage-end               starts the API; does nothing without an outage.
#
# The storage-failure drill, on a Linux host with a NAS share mounted soft at
# <dir>/nora (tools/media/README.md, "The testbed"):
#   nas <dir>           fails unless <dir>/nora is an NFS or SMB mount point,
#                       mounted soft; writes NAS_DIR=<dir> to testbed/.env, so
#                       compose adds src/docker-compose.nas.yml; recreates the
#                       API and Worker, then runs nora's step.
#   nora's step         creates nora, her storage root /data/originals/nas/nora.
#                       Then, unless the share is unmounted or mounted hard, it
#                       copies mira's library there once (marked by
#                       .anichron-seeded), crawls it while nora has no assets,
#                       waiting up to first_crawl_deadline, and likes, stars and
#                       hides her memories on strides while she has none of them.
#   count <user>        the share's mount, the user's active and soft-deleted
#                       assets and their likes, stars and hides, then what changed
#                       since the last count, by asset id, and the latest finished
#                       crawl's outcome as the work queue shows it; keeps the count
#                       in testbed/.count-<user>.json.
#   stage-video <user>  writes a new video, the only one, into .incoming/ at the
#                       root of the user's share, where a crawl never looks.
#
# For scripts/hands-on.sh: `cases` prints the checklist's case ids and `arities`
# the commands a check may run, both without the generator image.
#
# Exit: 0 done; 1 a step failed, the reason on stderr; 2 usage.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
testbed="$root/testbed"
media="$root/tools/media"
port="${DEVICE_PORT:-8090}"
local_url="http://127.0.0.1:$port"
serve_port=443
base="$local_url/api/v1"
image="anichron-media"

compose_vars="$root/src/docker-compose.device.env"
admin_passphrase="admin testbed passphrase"
mira_passphrase="mira testbed passphrase"
alice_passphrase="alice testbed passphrase"
nora_passphrase="nora testbed passphrase"
crawl_deadline=600
first_crawl_deadline=3600
# The work queue's largest page, and how many latest_crawl reads before it gives up.
work_page_size=200
work_pages=10
nas_root=/data/originals/nas
seeded=.anichron-seeded
migrate_tail=30
due_tries=30
# The first request to a new Tailscale name waits for its certificate.
health_timeout=30
knobs="$testbed/knobs.env"
outage_timer="$testbed/.outage"
# 0.0007 days: about a minute. The lease and the cancel grace: within WorkerSettings.Validate's bounds.
fast_knobs=(
  Jwt__AccessTokenMinutes=1
  Worker__IngestionRetryMaxDays=0.0007
  Worker__WorkLeaseSeconds=15
  Worker__WorkCancelGraceSeconds=5
  Worker__WorkItemRetentionDays=0.0007
  RateLimit__RefreshPermitLimit=1000
)

# nas_dir: the NAS_DIR testbed/.env holds; empty when it holds none.
nas_dir() {
  sed -n 's/^NAS_DIR=//p' "$testbed/.env" 2>/dev/null | tail -n 1
}

compose() {
  local files=(-f "$root/src/docker-compose.device.yml")
  if [ -n "$(nas_dir)" ]; then
    mkdir -p "$testbed/nas"
    files+=(-f "$root/src/docker-compose.nas.yml")
  fi
  docker compose --env-file "$compose_vars" --env-file "$testbed/.env" "${files[@]}" "$@"
}

say() { printf 'testbed: %s\n' "$*"; }
die() { printf 'testbed: %s\n' "$*" >&2; exit 1; }

generator() {
  docker run --rm --user "$(id -u):$(id -g)" --env-file "$testbed/.env" \
    -v "$media:/tools:ro" -v "$testbed:/testbed" "$image" python /tools/testbed.py "$@"
}

stamp() {
  (cd "$media" && find . -type f ! -path '*/__pycache__/*' ! -name 'test_*.py' | LC_ALL=C sort | xargs shasum -a 256) | shasum -a 256 | cut -d' ' -f1
}

# image_of <service>: the image compose gives the service, with DEVICE_API_IMAGE unset.
image_of() {
  DEVICE_API_IMAGE='' compose config --format json "$1" | jq -r --arg service "$1" '.services[$service].image'
}

# running_image: the running API container's image; empty when none runs.
running_image() {
  local api
  api="$(running anichron-api)"
  [ -z "$api" ] || docker inspect "$api" | jq -r '.[0].Config.Image'
}

# api_image: the API image in use; empty when no API runs and DEVICE_API_IMAGE is unset.
api_image() {
  if [ -n "${DEVICE_API_IMAGE:-}" ]; then
    printf '%s\n' "$DEVICE_API_IMAGE"
  else
    running_image
  fi
}

# device_image <image>: the image as DEVICE_API_IMAGE: empty for edge's, which runs on the named
# volumes; any other is a branch run, on throwaway state.
device_image() {
  [ -z "${1:-}" ] || [ "$1" = "$(image_of anichron-api)" ] || printf '%s\n' "$1"
}

# branch_run <image>: whether the image's branch run is running: the API on it, the database on tmpfs.
branch_run() {
  local db
  db="$(running anichron-db)"
  [ -n "$db" ] && [ "$(running_image)" = "$1" ] \
    && [ -n "$(docker inspect --format '{{range .Mounts}}{{if eq .Type "tmpfs"}}tmpfs{{end}}{{end}}' "$db")" ]
}

# own_proxies: gives the proxies volume in use, once made, to the Worker image's user, as
# docs/self-hosting.md, "Storage", does.
own_proxies() {
  local volume
  volume="$(compose config --format json | jq -r --arg key "device${DEVICE_API_IMAGE:+_throwaway}_proxies" '.volumes[$key].name')"
  docker volume inspect "$volume" >/dev/null 2>&1 || return 0
  docker run --rm --user 0 --entrypoint sh -v "$volume:/data/proxies" "$(image_of anichron-worker)" \
    -c 'chown -R "$APP_UID:$APP_UID" /data/proxies'
}

# start [service...]: compose up; a failed anichron-migrate stops the script with the end of its log.
start() {
  own_proxies
  compose up --detach --wait --quiet-pull "$@" && return
  local code
  code="$(compose ps --all --format '{{.ExitCode}}' anichron-migrate)"
  [ -n "$code" ] && [ "$code" != 0 ] || die "the containers did not start"
  compose logs --no-color --tail "$migrate_tail" anichron-migrate >&2
  die "anichron-migrate failed (exit $code). To start the testbed afresh, deleting edge's database and proxies too: scripts/testbed.sh reset"
}

# stack <API image>: starts the containers on the image, edge's when empty. Another image continues
# its branch run, or else starts one from no containers and empty throwaway proxies.
stack() {
  local image
  image="$(device_image "${1:-}")"
  if [ -z "$image" ]; then
    DEVICE_API_IMAGE='' start
  elif branch_run "$image"; then
    DEVICE_API_IMAGE="$image" start --no-deps anichron-migrate anichron-api anichron-worker
  else
    compose down
    docker volume rm --force "$(DEVICE_API_IMAGE="$image" compose config --format json | jq -r '.volumes.device_throwaway_proxies.name')" >/dev/null
    DEVICE_API_IMAGE="$image" start
  fi
}

# pull [API image]: every image, but the API's when another image than edge is given.
pull() {
  if [ -n "${1:-}" ] && [ "$1" != "$(image_of anichron-api)" ]; then
    compose pull --quiet anichron-db anichron-worker
  else
    compose pull --quiet
  fi
}

# pulled <image>: {image, revision} of the local image.
pulled() {
  docker image inspect "$1" | jq --arg image "$1" '{image: $image, revision: (.[0].Config.Labels["org.opencontainers.image.revision"] // null)}'
}

pull_images() {
  local image edge api=null
  image="$(api_image)"
  edge="$(image_of anichron-api)"
  pull "$image"
  if [ -z "$image" ] || [ "$image" = "$edge" ]; then
    api="$(pulled "$edge")"
  fi
  jq -nc --argjson api "$api" --argjson worker "$(pulled "$(image_of anichron-worker)")" '{api: $api, worker: $worker}'
}

logs() {
  local until
  until="$(jq -nr --arg u "$2" '$u | fromdate + 1 | todate')" || die "$2 is not a UTC time (YYYY-MM-DDTHH:MM:SSZ)"
  compose logs --no-color --timestamps --since "$1" --until "$until" anichron-api anichron-worker
}

env_file() {
  grep -qs '^JWT_SECRET=' "$testbed/.env" && return
  local zone
  zone="$(readlink /etc/localtime | sed 's#.*/zoneinfo/##')"
  mkdir -p "$testbed"
  (umask 077 && printf 'TZ=%s\nJWT_SECRET=%s\n' "${zone:-UTC}" "$(openssl rand -base64 48 | tr -d '\n')" >"$testbed/.env")
  say "created testbed/.env (TZ=${zone:-UTC})"
}

build_image() {
  docker build --quiet --tag "$image" "$media" >/dev/null
}

# names <cases | scenarios>: the generator's ids as a JSON array, from the bare stage of its image.
names() {
  docker build --quiet --target names --tag "$image:names" "$media" >/dev/null
  docker run --rm -v "$media:/tools:ro" "$image:names" python /tools/testbed.py "$1"
}

library() {
  build_image
  local want
  want="$(stamp)"
  if [ ! -d "$testbed/mira" ] || [ "$(cat "$testbed/.stamp" 2>/dev/null)" != "$want" ]; then
    say "generating the library"
    generator generate
    printf '%s\n' "$want" >"$testbed/.stamp"
  else
    generator checklist
  fi
}

# api <method> <path> [token] [json]: the body on stdout; fails on an error status.
# A 429 waits a minute and tries again.
api() {
  local method="$1" path="$2" token="${3:-}" body="${4:-}" response status
  local args=(-sS -X "$method" -H 'Content-Type: application/json' -w '\n%{http_code}')
  [ -n "$token" ] && args+=(-H "Authorization: Bearer $token")
  [ -n "$body" ] && args+=(--data "$body")
  while :; do
    response="$(curl "${args[@]}" "$base$path")"
    status="${response##*$'\n'}"
    [ "$status" = 429 ] || break
    say "rate limited; waiting a minute" >&2
    sleep 60
  done
  printf '%s' "${response%$'\n'*}"
  [ "${status:0:1}" = 2 ]
}

login() {
  api POST /auth/login/mobile "" "$(jq -nc --arg u "$1" --arg p "$2" '{usernameOrEmail: $u, password: $p}')" \
    | jq -r '.accessToken // empty'
}

change_passphrase() {
  local token
  token="$(login "$1" "$2")" || true
  [ -n "$token" ] || die "cannot sign in as $1 to change the passphrase"
  api POST /users/me/password "$token" \
    "$(jq -nc --arg c "$2" --arg n "$3" '{currentPassword: $c, newPassword: $n}')" >/dev/null \
    || die "cannot change $1's passphrase"
}

# user_id <admin token> <name>
user_id() {
  api GET /users "$1" | jq -r --arg n "$2" '.[] | select(.username == $n) | .id'
}

# root_of <user>: the user's storage root in the containers.
root_of() {
  if [ "$1" = nora ]; then
    printf '%s\n' "$nas_root/nora"
  else
    printf '%s\n' "/data/originals/$1"
  fi
}

# storage_config <admin token> <user id> <name>: the id of the user's config at their root.
storage_config() {
  api GET "/admin/storage-configs?userId=$2" "$1" | jq -r --arg r "$(root_of "$3")" '.[] | select(.rootPath == $r) | .id'
}

user() {
  local admin="$1" name="$2" passphrase="$3" id temporary=""
  id="$(user_id "$admin" "$name")"
  if [ -z "$id" ]; then
    local created
    created="$(api POST /users "$admin" "$(jq -nc --arg n "$name" '{username: $n, email: ($n + "@example.com")}')")" \
      || die "cannot create $name"
    id="$(jq -r .id <<<"$created")"
    temporary="$(jq -r .temporaryPassword <<<"$created")"
    say "created $name"
  fi
  if [ -z "$(storage_config "$admin" "$id" "$name")" ]; then
    api POST /admin/storage-configs "$admin" "$(jq -nc --arg u "$id" --arg r "$(root_of "$name")" '{userId: $u, rootPath: $r}')" >/dev/null \
      || die "cannot add $name's storage config"
    say "added $name's storage config"
  fi
  [ -n "$(login "$name" "$passphrase")" ] && return
  if [ -z "$temporary" ]; then
    temporary="$(api POST "/users/$id/password-reset" "$admin" | jq -r .temporaryPassword)" || die "cannot reset $name's passphrase"
  fi
  change_passphrase "$name" "$temporary" "$passphrase"
  say "set $name's passphrase"
}

admin_login() {
  login admin "$admin_passphrase"
}

setup() {
  local admin
  admin="$(admin_login)" || true
  if [ -z "$admin" ]; then
    local temporary
    temporary="$("$root/scripts/migrate-passphrase.sh" --env-file "$compose_vars" --env-file "$testbed/.env" \
      "$root/src/docker-compose.device.yml")" \
      || die "cannot read the admin's temporary password from anichron-migrate's log"
    change_passphrase admin "$temporary" "$admin_passphrase"
    say "set the admin's passphrase"
    admin="$(admin_login)" || true
    [ -n "$admin" ] || die "cannot sign in as the admin"
  fi
  user "$admin" mira "$mira_passphrase"
  user "$admin" alice "$alice_passphrase"
  [ -z "$(nas_dir)" ] || user "$admin" nora "$nora_passphrase"
}

tailscale_cli() {
  command -v tailscale 2>/dev/null && return
  local app=/Applications/Tailscale.app/Contents/MacOS/Tailscale
  [ -x "$app" ] && printf '%s\n' "$app"
}

# serve: the URL to open, over Tailscale when it is installed.
serve() {
  local cli name
  cli="$(tailscale_cli)" || true
  if [ -z "$cli" ]; then
    printf '%s\n' "$local_url"
    return
  fi
  "$cli" serve --bg --https="$serve_port" "$local_url" >/dev/null || die "tailscale serve failed"
  name="$("$cli" status --json | jq -r '.Self.DNSName | rtrimstr(".")')" || die "tailscale status failed"
  printf 'https://%s\n' "$name"
}

# crawl_of <user> <seconds>: queues the crawl of the user's config at their root as the admin and waits up to
# the seconds for it to finish. A crawl already queued is the one it waits on.
crawl_of() {
  local name="$1" limit="$2" admin config item id status deadline=$((SECONDS + $2))
  admin="$(admin_login)" || true
  [ -n "$admin" ] || die "cannot sign in as the admin: run scripts/testbed.sh first"
  config="$(storage_config "$admin" "$(user_id "$admin" "$name")" "$name")"
  [ -n "$config" ] || die "$name has no storage config: run scripts/testbed.sh first"
  item="$(api POST /admin/work-items "$admin" "$(jq -nc --arg c "$config" '{kind: "Crawl", storageConfigId: $c}')")" \
    || die "cannot queue $name's crawl: $item"
  id="$(jq -r .id <<<"$item")"
  say "crawling $name's library"
  while :; do
    status="$(jq -r .status <<<"$item")"
    case "$status" in Succeeded | Failed | Cancelled) break ;; esac
    [ "$SECONDS" -lt "$deadline" ] || die "crawl $id is still $status after ${limit}s"
    sleep 2
    item="$(api GET "/admin/work-items/$id" "$admin")" || {
      admin="$(admin_login)" || true
      item="$(api GET "/admin/work-items/$id" "$admin")" || die "cannot read crawl $id: $item"
    }
  done
  [ "$status" = Succeeded ] || die "crawl $id $status: $(jq -r '.error // "no error recorded"' <<<"$item")"
  say "crawled: $status"
}

# crawl: mira's crawl, waiting up to crawl_deadline seconds.
crawl() {
  crawl_of mira "$crawl_deadline"
}

up() {
  env_file
  pull "${DEVICE_API_IMAGE:-}"
  library
  stack "${DEVICE_API_IMAGE:-}"
  setup
  [ -z "$(nas_dir)" ] || nora_step
  announce
}

# show <url>: the URL to open, the logins and the checklist.
show() {
  cat <<EOF

Anichron testbed: $1
  admin  $admin_passphrase
  mira   $mira_passphrase
  alice  $alice_passphrase
EOF
  [ -z "$(nas_dir)" ] || printf '  nora   %s\n' "$nora_passphrase"
  cat <<EOF
Checklist: $testbed/CHECKLIST.md
EOF
  if command -v qrencode >/dev/null; then
    qrencode -t ANSIUTF8 "$1"
  fi
}

announce() {
  local url
  url="$(serve)"
  show "$url"
}

phone() {
  local url
  need_api
  local_url="http://127.0.0.1:$(running_port)"
  url="$(serve)"
  show "$url"
  curl -fsS --max-time "$health_timeout" -o /dev/null "$url/api/v1/healthz" || die "$url/api/v1/healthz doesn't answer"
}

existing() {
  [ -f "$testbed/.env" ] && [ -d "$testbed/mira" ] || die "no testbed yet: run scripts/testbed.sh first"
}

reset() {
  env_file
  compose down --volumes
  [ -d "$testbed" ] && chmod -R u+rwX "$testbed"
  for library in mira alice; do
    [ -d "$testbed/$library" ] && chmod -R go+rX "$testbed/$library"
  done
  rm -rf "$testbed/stash" "$testbed/.stamp" "$testbed/.scenarios" "$knobs" "$testbed"/.count-*.json
  up
}

reload() {
  existing
  local image
  image="$(api_image)"
  pull "$image"
  stack "$image"
  setup
  [ -z "$(nas_dir)" ] || nora_step
  announce
}

# running <service>: the service's container id; empty when it isn't running.
running() {
  compose ps -q "$1"
}

need_api() {
  [ -n "$(running anichron-api)" ] || die "the API isn't running: run scripts/testbed.sh first"
}

# running_port: the loopback port the running API is published on.
running_port() {
  local address
  address="$(compose port anichron-api 8080)" || die "cannot read the API's port"
  printf '%s\n' "${address##*:}"
}

# recreate: the API and Worker, on the image and port the API runs on now.
recreate() {
  local image port
  need_api
  image="$(api_image)"
  port="$(running_port)"
  DEVICE_API_IMAGE="$(device_image "$image")" DEVICE_PORT="$port" \
    compose up --detach --wait --no-deps --force-recreate anichron-api anichron-worker
}

fast() {
  need_api
  printf '%s\n' "${fast_knobs[@]}" >"$knobs"
  recreate
  say "fast mode: $(paste -sd ' ' "$knobs")"
}

normal() {
  rm -f "$knobs"
  recreate
  say "normal mode"
}

# sql <name> [value] < statement: runs the statement on the testbed's database, its arguments bound as
# :'name' and :'value'; prints the row it selects.
sql() {
  compose exec -T anichron-db psql -X -q -v ON_ERROR_STOP=1 -tA -F ' ' -U anichron_device -d anichron -v name="$1" -v value="${2:-}"
}

# change <name> <message when nothing matches> [value] < statement: the statement selects how many rows it
# matched and how many it changed; prints the second.
change() {
  local matched changed
  read -r matched changed < <(sql "$1" "${3:-}") || die "cannot reach the testbed's database"
  [ "${matched:-0}" -gt 0 ] || die "$2"
  printf '%s\n' "$changed"
}

expire_session() {
  local expired
  expired="$(change "$1" "no user $1" <<'SQL'
WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name'))),
expired AS (
  UPDATE "RefreshTokens" t SET "ExpiresAt" = now() - interval '1 second'
  FROM u WHERE t."UserId" = u."Id" AND t."ExpiresAt" > now()
  RETURNING 1)
SELECT (SELECT count(*) FROM u), (SELECT count(*) FROM expired);
SQL
  )"
  say "expired $expired of $1's sessions"
}

unlock() {
  local cleared
  read -r cleared < <(sql '' <<'SQL'
WITH cleared AS (DELETE FROM "SignInFailures" RETURNING 1) SELECT count(*) FROM cleared;
SQL
  ) || die "cannot reach the testbed's database"
  say "cleared the wrong sign-in tries of $cleared names"
}

due() {
  local since backdated queued tries
  read -r since < <(sql "$1" <<<'SELECT now();') || die "cannot reach the testbed's database"
  backdated="$(change "$1" "$1 is not a periodic kind (WorkScheduleIntervals)" <<'SQL'
WITH s AS (SELECT "Kind", "IntervalHours" FROM "WorkScheduleIntervals" WHERE "Kind" = :'name'),
backdated AS (
  UPDATE "WorkItems" w SET "FinishedAt" = w."FinishedAt" - make_interval(hours => s."IntervalHours")
  FROM s WHERE w."Kind" = s."Kind" AND w."FinishedAt" IS NOT NULL
  RETURNING 1)
SELECT (SELECT count(*) FROM s), (SELECT count(*) FROM backdated);
SQL
  )"
  for ((tries = 0; ; tries++)); do
    read -r queued _ < <(sql "$1" "$since" <<'SQL'
SELECT count(*) FROM "WorkItems"
WHERE "Kind" = :'name' AND "RequestedAt" >= :'value'::timestamptz;
SQL
    ) || die "cannot reach the testbed's database"
    [ "${queued:-0}" -gt 0 ] && break
    [ "$tries" -lt "$due_tries" ] || die "$1 was not queued after the backdate: the scheduler's due rule no longer matches it, or one was already queued"
    sleep 2
  done
  say "$1 is queued ($backdated finished items backdated)"
}

# above_0 <number>: exits with a usage error on anything but a whole number above 0.
above_0() {
  [[ "$1" =~ ^[1-9][0-9]*$ ]] || { echo "not a whole number above 0: $1" >&2; exit 2; }
}

unsee() {
  local days
  days="$(change "$1" "no user $1" <<'SQL'
WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name'))),
unseen AS (DELETE FROM "SeenDays" s USING u WHERE s."UserId" = u."Id" RETURNING 1)
SELECT (SELECT count(*) FROM u), (SELECT count(*) FROM unseen);
SQL
  )"
  say "$days of $1's days are unseen again"
}

unvisit() {
  local lists
  lists="$(change "$1" "no user $1" <<'SQL'
WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name'))),
forgotten AS (DELETE FROM "LibraryVisits" v USING u WHERE v."UserId" = u."Id" RETURNING 1)
SELECT (SELECT count(*) FROM u), (SELECT count(*) FROM forgotten);
SQL
  )"
  say "forgot $1's visits of $lists lists"
}

default_settings() {
  change "$1" "no user $1" >/dev/null <<'SQL'
WITH changed AS (
  UPDATE "Users" SET "Language" = NULL, "Glass_Blur" = NULL, "Glass_Opacity" = NULL,
    "StoryOpeningEnabled" = TRUE, "StoryReactionsEnabled" = TRUE, "StoryYearChangeEnabled" = TRUE
  WHERE "Username" = lower(trim(:'name'))
  RETURNING 1)
SELECT count(*), count(*) FROM changed;
SQL
  say "$1 has the default settings"
}

hide() {
  above_0 "$2"
  local users shown hidden
  read -r users shown hidden < <(sql "$1" "$2" <<'SQL'
WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name'))),
shown AS (
  SELECT a."Id", a."FilePath", u."Id" AS "UserId"
  FROM u
  JOIN "StorageConfigs" c ON c."UserId" = u."Id" AND NOT c."IsDisabled"
  JOIN "MediaAssets" a ON a."StorageConfigId" = c."Id"
  WHERE NOT a."IsSoftDeleted" AND NOT a."IsLivePhotoVideo" AND a."BurstId" IS NULL
    AND a."FilePath" NOT LIKE 'features/%'
    AND NOT EXISTS (
      SELECT 1 FROM "Interactions" i WHERE i."AssetId" = a."Id" AND i."UserId" = u."Id" AND i."HiddenAt" IS NOT NULL)),
hidden AS (
  INSERT INTO "Interactions" ("Id", "UserId", "AssetId", "IsStarred", "IsLiked", "HiddenAt", "ViewCount")
  SELECT gen_random_uuid(), "UserId", "Id", FALSE, FALSE, now(), 0
  FROM (SELECT * FROM shown WHERE (SELECT count(*) FROM shown) >= :'value'::int ORDER BY "FilePath" LIMIT :'value'::int) s
  ON CONFLICT ("UserId", "AssetId") DO UPDATE SET "HiddenAt" = excluded."HiddenAt"
  RETURNING 1)
SELECT (SELECT count(*) FROM u), (SELECT count(*) FROM shown), (SELECT count(*) FROM hidden);
SQL
  ) || die "cannot reach the testbed's database"
  [ "$users" -gt 0 ] || die "no user $1"
  [ "$hidden" -gt 0 ] || die "$1 has only $shown memories to hide"
  say "hid $hidden of $1's memories"
}

unhide() {
  local shown
  shown="$(change "$1" "no user $1" <<'SQL'
WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name'))),
shown AS (
  UPDATE "Interactions" i SET "HiddenAt" = NULL
  FROM u WHERE i."UserId" = u."Id" AND i."HiddenAt" IS NOT NULL
  RETURNING 1)
SELECT (SELECT count(*) FROM u), (SELECT count(*) FROM shown);
SQL
  )"
  say "$shown of $1's hidden memories are shown again"
}

age_hides() {
  above_0 "$2"
  local aged
  aged="$(change "$1" "$1 has hidden no memories" "$2" <<'SQL'
WITH aged AS (
  UPDATE "Interactions" i SET "HiddenAt" = i."HiddenAt" - make_interval(days => :'value'::int)
  FROM "Users" u
  WHERE u."Username" = lower(trim(:'name')) AND i."UserId" = u."Id" AND i."HiddenAt" IS NOT NULL
  RETURNING 1)
SELECT count(*), count(*) FROM aged;
SQL
  )"
  say "moved $aged of $1's hides $2 days back"
}

# before_state <prepare's JSON>: hides and stars mira's memories at the paths, and nothing else about them.
before_state() {
  local paths wanted found
  paths="$(jq -c '([.hide[] | {(.): "hide"}] + [.star[] | {(.): "star"}]) | add // {}' <<<"$1")"
  [ "$paths" != '{}' ] || return 0
  read -r wanted found < <(sql mira "$paths" <<'SQL'
WITH wanted AS (SELECT key AS "FilePath", value AS "State" FROM jsonb_each_text(:'value'::jsonb)),
done AS (
  INSERT INTO "Interactions" ("Id", "UserId", "AssetId", "IsStarred", "IsLiked", "HiddenAt", "ViewCount")
  SELECT gen_random_uuid(), u."Id", a."Id", w."State" = 'star', FALSE, CASE WHEN w."State" = 'hide' THEN now() END, 0
  FROM wanted w
  JOIN "MediaAssets" a ON a."FilePath" = w."FilePath" AND NOT a."IsSoftDeleted"
  JOIN "StorageConfigs" c ON c."Id" = a."StorageConfigId" AND NOT c."IsDisabled"
  JOIN "Users" u ON u."Id" = c."UserId" AND u."Username" = :'name'
  ON CONFLICT ("UserId", "AssetId") DO UPDATE SET "IsStarred" = excluded."IsStarred", "HiddenAt" = excluded."HiddenAt"
  RETURNING 1)
SELECT (SELECT count(*) FROM wanted), (SELECT count(*) FROM done);
SQL
  ) || die "cannot reach the testbed's database"
  [ "$wanted" = "$found" ] || die "only $found of the scenario's $wanted files are in mira's library: run scripts/testbed.sh crawl"
}

# scratch: the user is deleted through the admin API, which refuses while work runs on their configs.
scratch() {
  local admin id answer deadline=$((SECONDS + crawl_deadline))
  existing
  admin="$(admin_login)" || true
  [ -n "$admin" ] || die "cannot sign in as the admin: run scripts/testbed.sh first"
  id="$(user_id "$admin" scratch)"
  if [ -n "$id" ]; then
    until answer="$(api DELETE "/users/$id" "$admin")"; do
      [ "$(jq -r '.code // empty' <<<"$answer")" = user_work_running ] || die "cannot delete the user scratch: $answer"
      [ "$SECONDS" -lt "$deadline" ] || die "work still runs on scratch after ${crawl_deadline}s"
      sleep 2
    done
    say "deleted the user scratch"
  fi
  mkdir -p "$testbed/scratch"
  find "$testbed/scratch" -mindepth 1 -delete
  say "testbed/scratch is empty"
}

start_api() {
  compose start --wait anichron-api
}

# end_timer: ends the outage's timer, unless its pid is another program's by now.
end_timer() {
  local pid
  pid="$(cat "$outage_timer" 2>/dev/null)" || return 0
  [ -n "$pid" ] && [[ "$(ps -o command= -p "$pid")" == *"testbed.sh outage "* ]] || return 0
  kill "$pid" 2>/dev/null || true
}

outage() {
  above_0 "$1"
  [ -f "$outage_timer" ] || [ -n "$(running anichron-api)" ] || die "the API isn't running: run scripts/testbed.sh first"
  end_timer
  : >"$outage_timer"
  compose stop anichron-api
  (trap '' HUP; sleep "$1"; start_api; rm -f "$outage_timer") </dev/null >/dev/null 2>&1 &
  printf '%s\n' "$!" >"$outage_timer"
  say "the API is stopped for $1 seconds"
}

outage_end() {
  if [ ! -f "$outage_timer" ]; then
    say "no outage"
    return
  fi
  end_timer
  start_api
  rm -f "$outage_timer"
  say "the API runs again"
}

# state_of <service>: {build, knobs} of the running container: its {image, revision}, and the fast_knobs
# its environment sets. build is null when it isn't running.
state_of() {
  local id
  id="$(running "$1")" || die "cannot list the containers"
  if [ -z "$id" ]; then
    echo '{"build": null, "knobs": {}}'
    return
  fi
  docker inspect "$id" | jq -c --args '.[0].Config
    | {build: {image: .Image, revision: (.Labels["org.opencontainers.image.revision"] // null)},
       knobs: ([.Env[]? | capture("^(?<key>[^=]+)=(?<value>.*)$") | select(.key | IN($ARGS.positional[]))] | from_entries)}' \
    "${fast_knobs[@]%%=*}"
}

status() {
  local api worker
  api="$(state_of anichron-api)"
  worker="$(state_of anichron-worker)"
  jq -nc --argjson api "$api" --argjson worker "$worker" \
    '{build: {api: $api.build, worker: $worker.build}, knobs: ($api.knobs + $worker.knobs)}'
}

down() {
  local cli
  compose down
  cli="$(tailscale_cli)" || true
  [ -z "$cli" ] || "$cli" serve --https="$serve_port" off
}

# prepare [scenario]: puts the scenario's folder, or every one's that has run, back to its subjects, and
# crawls what that changed, twice: undoing a swap can remove both files for one crawl
# (docs/architecture/ingestion.md). Prints the generator's JSON.
prepare() {
  local before
  before="$(generator prepare "$@")" || die "cannot put the scenarios' files back"
  if [ "$(jq .changed <<<"$before")" = true ]; then
    crawl >&2
    crawl >&2
  fi
  printf '%s\n' "$before"
}

scenario() {
  local before
  existing
  before="$(prepare "$1")"
  before_state "$before"
  generator scenario "$1" | sed 's/^/testbed: /'
  crawl
}

baseline() {
  local name
  existing
  outage_end
  normal
  unlock
  setup
  build_image
  prepare >/dev/null
  : >"$testbed/.scenarios"
  for name in mira alice; do
    unhide "$name"
    unsee "$name"
    unvisit "$name"
    default_settings "$name"
  done
}

# mount_of <path>: "<type> <options>" of the topmost mount at exactly the path; empty when none. It never
# resolves or reads the path.
mount_of() {
  findmnt -n -r -C -M "$1" -o FSTYPE,OPTIONS 2>/dev/null | tail -n 1
}

# share_problem <path>: why the path is no share the drill can use; empty when it is an NFS or SMB mount, soft,
# that answers. Only a soft mount is read.
share_problem() {
  local fstype options
  read -r fstype options < <(mount_of "$1") || true
  case "$fstype" in
    nfs | nfs4) [[ ",$options," == *,soft,* || ",$options," == *,softerr,* ]] || { echo "$1 is mounted hard: remount it soft"; return; } ;;
    cifs | smb3) [[ ",$options," != *,hard,* ]] || { echo "$1 is mounted hard: remount it soft"; return; } ;;
    "") echo "$1 is not a mount point: mount the NAS share there"; return ;;
    *) echo "$1 is a $fstype mount, not NFS or SMB"; return ;;
  esac
  ls -A "$1" >/dev/null 2>&1 || echo "$1 does not answer"
}

# need_share <path>: fails unless the path is a share the drill can use.
need_share() {
  local problem
  problem="$(share_problem "$1")"
  [ -z "$problem" ] || die "$problem"
}

# nas <dir>: the drill's host setup.
nas() {
  local dir
  existing
  need_api
  [ -d "$1" ] || die "$1 is not a folder"
  dir="$(cd "$1" && pwd -P)"
  [[ "$dir" =~ ^[A-Za-z0-9_./-]+$ ]] || die "$dir: the folder's path may hold only letters, digits, '.', '_', '-' and '/'"
  need_share "$dir/nora"
  { grep -v '^NAS_DIR=' "$testbed/.env" || true; printf 'NAS_DIR=%s\n' "$dir"; } >"$testbed/.env.new"
  chmod 600 "$testbed/.env.new"
  mv "$testbed/.env.new" "$testbed/.env"
  say "NAS_DIR=$dir"
  recreate
  setup
  nora_step
  announce
}

# asset_counts <user>: the user's active assets, and their interactions, as two numbers.
asset_counts() {
  local counts
  counts="$(sql "$1" <<'SQL'
WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name')))
SELECT
  (SELECT count(*) FROM u JOIN "StorageConfigs" c ON c."UserId" = u."Id"
     JOIN "MediaAssets" a ON a."StorageConfigId" = c."Id" WHERE NOT a."IsSoftDeleted"),
  (SELECT count(*) FROM u JOIN "Interactions" i ON i."UserId" = u."Id");
SQL
  )" || die "cannot reach the testbed's database"
  printf '%s\n' "$counts"
}

# mark <user>: likes, stars and hides the user's memories, each on its own stride in path order, so every folder
# holds all three.
mark() {
  local marked
  marked="$(change "$1" "$1 has no memories to mark" <<'SQL'
WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name'))),
ranked AS (
  SELECT a."Id", u."Id" AS "UserId", row_number() OVER (ORDER BY a."FilePath") AS n
  FROM u
  JOIN "StorageConfigs" c ON c."UserId" = u."Id" AND NOT c."IsDisabled"
  JOIN "MediaAssets" a ON a."StorageConfigId" = c."Id"
  WHERE NOT a."IsSoftDeleted" AND NOT a."IsLivePhotoVideo"),
marked AS (
  INSERT INTO "Interactions" ("Id", "UserId", "AssetId", "IsStarred", "IsLiked", "HiddenAt", "ViewCount")
  SELECT gen_random_uuid(), "UserId", "Id", n % 5 = 1, n % 3 = 0, CASE WHEN n % 7 = 2 THEN now() END, 0
  FROM ranked WHERE n % 3 = 0 OR n % 5 = 1 OR n % 7 = 2
  ON CONFLICT ("UserId", "AssetId") DO UPDATE
    SET "IsStarred" = excluded."IsStarred", "IsLiked" = excluded."IsLiked", "HiddenAt" = excluded."HiddenAt"
  RETURNING 1)
SELECT (SELECT count(*) FROM ranked), (SELECT count(*) FROM marked);
SQL
  )"
  say "liked, starred or hid $marked of $1's memories"
}

# nora_step: nora's step, past her person; each part skipped once done, all of them while the share is unusable.
nora_step() {
  local share problem counts assets interactions
  share="$(nas_dir)/nora"
  problem="$(share_problem "$share")"
  if [ -n "$problem" ]; then
    say "nora's library is left as it is: $problem"
    return
  fi
  if [ ! -e "$share/$seeded" ]; then
    say "copying mira's library to nora's share"
    cp -a "$testbed/mira/." "$share/" || die "cannot copy mira's library to $share"
    : >"$share/$seeded"
  fi
  counts="$(asset_counts nora)"
  read -r assets interactions <<<"$counts"
  [ "${assets:-0}" -gt 0 ] || crawl_of nora "$first_crawl_deadline"
  [ "${interactions:-0}" -gt 0 ] || mark nora
}

# username <name>: exits with a usage error on anything but a plain username, which count keeps a file for.
username() {
  [[ "$1" =~ ^[A-Za-z0-9][A-Za-z0-9._-]*$ ]] || { echo "not a username: $1" >&2; exit 2; }
}

# share_of <user>: the host path of the user's share; fails when their root is not on the NAS.
share_of() {
  local root dir
  root="$(root_of "$1")"
  [[ "$root" == "$nas_root"/* ]] || { echo "$1's storage root $root is not on the NAS"; return 1; }
  dir="$(nas_dir)"
  [ -n "$dir" ] || { echo "no NAS share yet: run scripts/testbed.sh nas <dir>"; return 1; }
  printf '%s\n' "$dir/${root#"$nas_root"/}"
}

# latest_crawl <admin token> <user id>: the latest finished crawl of the user's configs, as the work queue lists
# it; null when none is listed.
latest_crawl() {
  local configs page after="" pages
  configs="$(api GET "/admin/storage-configs?userId=$2" "$1" | jq -c '[.[].id]')" || return 1
  for ((pages = 0; pages < work_pages; pages++)); do
    page="$(api GET "/admin/work-items?group=Finished&pageSize=$work_page_size${after:+&after=$after}" "$1")" || return 1
    jq -e --argjson c "$configs" 'any(.items[]; .kind == "Crawl" and IN(.storageConfigId; $c[]))' <<<"$page" >/dev/null \
      && { jq -c --argjson c "$configs" '[.items[] | select(.kind == "Crawl" and IN(.storageConfigId; $c[]))][0]' <<<"$page"; return; }
    after="$(jq -r '.next // empty | @uri' <<<"$page")"
    [ -n "$after" ] || break
  done
  echo null
}

# count <user>
count() {
  username "$1"
  local share fstype options found users assets file="$testbed/.count-$1.json" at admin id crawl
  if share="$(share_of "$1")"; then
    read -r fstype options < <(mount_of "$share") || true
    say "share $share: ${fstype:-not mounted}${options:+ $options}"
  fi
  found="$(sql "$1" <<'SQL'
WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name')))
SELECT (SELECT count(*) FROM u), (
  SELECT coalesce(jsonb_agg(jsonb_build_object(
      'id', a."Id", 'path', a."FilePath", 'deleted', a."IsSoftDeleted",
      'liked', coalesce(i."IsLiked", FALSE), 'starred', coalesce(i."IsStarred", FALSE), 'hidden', i."HiddenAt" IS NOT NULL)
    ORDER BY a."FilePath"), '[]'::jsonb)
  FROM u
  JOIN "StorageConfigs" c ON c."UserId" = u."Id"
  JOIN "MediaAssets" a ON a."StorageConfigId" = c."Id"
  LEFT JOIN "Interactions" i ON i."AssetId" = a."Id" AND i."UserId" = u."Id");
SQL
  )" || die "cannot reach the testbed's database"
  read -r users assets <<<"$found"
  [ "${users:-0}" -gt 0 ] || die "no user $1"
  at="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  printf '%s\n' "$assets" >"$file.now"
  jq -nr --arg user "$1" --slurpfile now "$file.now" --slurpfile before <(cat "$file" 2>/dev/null || echo null) '
    def marks: [if .liked then "liked" else empty end, if .starred then "starred" else empty end,
      if .hidden then "hidden" else empty end] | if length == 0 then "none" else join(" ") end;
    def line: "  \(.id) \(.path)";
    $now[0] as $now
    | ($now | map(select(.deleted | not))) as $active
    | "\($user): \($active | length) active, \($now | map(select(.deleted)) | length) soft-deleted;"
      + " \($active | map(select(.liked)) | length) liked, \($active | map(select(.starred)) | length) starred,"
      + " \($active | map(select(.hidden)) | length) hidden",
    if $before[0] == null then "no earlier count to compare with"
    else
      ($before[0].assets | map({key: .id, value: .}) | from_entries) as $was
      | ($now | map({key: .id, value: .}) | from_entries) as $is
      | [["soft-deleted", [$now[] | select(.deleted and $was[.id] != null and ($was[.id].deleted | not)) | line]],
         ["restored", [$now[] | select((.deleted | not) and $was[.id].deleted == true) | line]],
         ["moved", [$now[] | select($was[.id] != null and $was[.id].path != .path) | "  \(.id) \($was[.id].path) -> \(.path)"]],
         ["new", [$now[] | select($was[.id] == null) | line]],
         ["gone", [$before[0].assets[] | select($is[.id] == null) | line]],
         ["interactions changed", [$now[] | select($was[.id] != null and ($was[.id] | marks) != marks)
           | "\(line): \($was[.id] | marks) -> \(marks)"]]] as $changes
      | "since the count at \($before[0].at): " + ([$changes[] | "\(.[0]) \(.[1] | length)"] | join(", ")),
        ($changes[] | select(.[1] | length > 0) | "\(.[0]):", .[1][])
    end'
  jq -c --arg at "$at" '{at: $at, assets: .}' "$file.now" >"$file"
  rm -f "$file.now"
  admin="$(admin_login)" || true
  id="$([ -z "$admin" ] || user_id "$admin" "$1")" || true
  crawl="$([ -z "$id" ] || latest_crawl "$admin" "$id")" || true
  if [ -z "$crawl" ]; then
    echo "latest crawl: the work queue cannot be read"
  elif [ "$crawl" = null ]; then
    echo "latest crawl: none finished in the work queue"
  else
    jq -r '"latest crawl: \(.status) at \(.finishedAt)\(if .resultIsPartial then " (partial)" else "" end)",
      (.result // {} | "  found \(.found // 0), ingested \(.ingested // 0), failed \(.failed // 0)"),
      (.result.reconciliation // {} | "  soft-deleted \(.softDeleted // 0), restored \(.autoRestored // 0), skipped because \(.skippedBecause // "nothing")"),
      (.error // empty | "  error: \(.)")' <<<"$crawl"
  fi
}

# stage-video <user>
stage_video() {
  username "$1"
  local share
  share="$(share_of "$1")" || die "$share"
  need_share "$share"
  build_image
  docker run --rm --user "$(id -u):$(id -g)" -v "$media:/tools:ro" -v "$share:/share" "$image" \
    python /tools/testbed.py stage-video /share | sed 's/^/testbed: /'
}

# usage: the header's first paragraph.
usage() {
  sed -n '2,/^#$/{/^#$/d;s/^# \{0,1\}//;p;}' "$0"
}

# arity <command>: how many arguments the command takes; a scenario takes none.
arity() {
  case "$1" in
    logs | hide | age-hides) echo 2 ;;
    expire-session | due | unsee | unvisit | default-settings | outage | nas | count | stage-video) echo 1 ;;
    *) echo 0 ;;
  esac
}

# The commands a check in tools/hands-on/checks.json may run, besides every scenario.
checkable=(fast normal crawl expire-session unlock due scratch hide age-hides unsee unvisit default-settings outage outage-end
  count stage-video)

# arities [command]...: each command's number of arguments, as one JSON object: every command a check may
# run, or the ones named, failing on a name a check may not run.
arities() {
  local name scenarios known
  scenarios="$(names scenarios | jq -r '.[]')"
  mapfile -t known < <(printf '%s\n' "${checkable[@]}" "$scenarios")
  [ $# -gt 0 ] || set -- "${known[@]}"
  for name in "$@"; do
    grep -qxF -- "$name" < <(printf '%s\n' "${known[@]}") || { echo "not a command a check may run: $name" >&2; exit 2; }
  done
  for name in "$@"; do
    jq -n --arg name "$name" --argjson arity "$(arity "$name")" '{($name): $arity}'
  done | jq -cs 'add // {}'
}

case "${1:-}" in
  "" | arities | -h | --help) ;;
  *) [ $# -eq $(($(arity "$1") + 1)) ] || exit 2 ;;
esac

case "${1:-}" in
  "") up ;;
  reset) reset ;;
  reload) reload ;;
  pull) pull_images ;;
  logs) logs "$2" "$3" ;;
  crawl) crawl ;;
  down) down ;;
  fast) fast ;;
  normal) normal ;;
  status) status ;;
  phone) phone ;;
  expire-session) expire_session "$2" ;;
  unlock) unlock ;;
  due) due "$2" ;;
  baseline) baseline ;;
  scratch) scratch ;;
  hide) hide "$2" "$3" ;;
  age-hides) age_hides "$2" "$3" ;;
  unsee) unsee "$2" ;;
  unvisit) unvisit "$2" ;;
  default-settings) default_settings "$2" ;;
  outage) outage "$2" ;;
  outage-end) outage_end ;;
  nas) nas "$2" ;;
  count) count "$2" ;;
  stage-video) stage_video "$2" ;;
  cases) names cases ;;
  arities) arities "${@:2}" ;;
  -h | --help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
  *)
    scenarios="$(names scenarios)"
    if ! jq -e --arg s "$1" 'index($s)' <<<"$scenarios" >/dev/null; then
      { usage; echo "scenarios: $(jq -r 'join(", ")' <<<"$scenarios")"; } >&2
      exit 2
    fi
    build_image
    scenario "$1"
    ;;
esac
