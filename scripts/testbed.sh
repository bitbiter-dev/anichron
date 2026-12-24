#!/usr/bin/env bash
# Usage: scripts/testbed.sh [reset | reload | pull | crawl | down | fast | normal | status
#                            | phone | logs <since> <until> | expire-session <user>
#                            | unlock | due <kind> | arities [command]... | <scenario>]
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
# A plain run leaves the folder of every scenario that has run as it is (listed
# in testbed/.scenarios) and prunes every other file under mira/ and alice/
# that no case writes. `reset` wipes the database and the proxies, takes back
# every scenario's changes and regenerates the library as new, then does a
# plain run. `reload` pulls the images, restarts the containers on them and
# sets up the users, keeping the database and the library. `pull` only pulls
# them and prints {api, worker}, each {image, revision} of the image pulled
# (api null when it isn't pulled). `reload` and `pull` leave the API image as
# it is when DEVICE_API_IMAGE, or else the running API container, names
# another one than edge. A scenario
# changes the library on disk, runs mira's crawl at once and prints where to
# look; `crawl` only runs the crawl. Either queues it as the admin and waits up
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
crawl_deadline=600
migrate_tail=30
due_tries=30
# The first request to a new Tailscale name waits for its certificate.
health_timeout=30
knobs="$testbed/knobs.env"
# 0.0007 days: about a minute. The lease and the cancel grace: within WorkerSettings.Validate's bounds.
fast_knobs=(
  Jwt__AccessTokenMinutes=1
  Worker__IngestionRetryMaxDays=0.0007
  Worker__WorkLeaseSeconds=15
  Worker__WorkCancelGraceSeconds=5
  Worker__WorkItemRetentionDays=0.0007
  RateLimit__RefreshPermitLimit=1000
)

compose() {
  docker compose --env-file "$compose_vars" --env-file "$testbed/.env" -f "$root/src/docker-compose.device.yml" "$@"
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

scenarios() {
  docker run --rm -v "$media:/tools:ro" "$image" python /tools/testbed.py scenarios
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

# storage_config <admin token> <user id> <name>: the id of the user's config at /data/originals/<name>.
storage_config() {
  api GET "/admin/storage-configs?userId=$2" "$1" | jq -r --arg r "/data/originals/$3" '.[] | select(.rootPath == $r) | .id'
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
    api POST /admin/storage-configs "$admin" "$(jq -nc --arg u "$id" --arg r "/data/originals/$name" '{userId: $u, rootPath: $r}')" >/dev/null \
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

# crawl: queues mira's crawl as the admin and waits up to crawl_deadline
# seconds for it to finish. A crawl already queued is the one it waits on.
crawl() {
  local admin config item id status deadline=$((SECONDS + crawl_deadline))
  admin="$(admin_login)" || true
  [ -n "$admin" ] || die "cannot sign in as the admin: run scripts/testbed.sh first"
  config="$(storage_config "$admin" "$(user_id "$admin" mira)" mira)"
  [ -n "$config" ] || die "mira has no storage config: run scripts/testbed.sh first"
  item="$(api POST /admin/work-items "$admin" "$(jq -nc --arg c "$config" '{kind: "Crawl", storageConfigId: $c}')")" \
    || die "cannot queue mira's crawl: $item"
  id="$(jq -r .id <<<"$item")"
  say "crawling mira's library"
  while :; do
    status="$(jq -r .status <<<"$item")"
    case "$status" in Succeeded | Failed | Cancelled) break ;; esac
    [ "$SECONDS" -lt "$deadline" ] || die "crawl $id is still $status after ${crawl_deadline}s"
    sleep 2
    item="$(api GET "/admin/work-items/$id" "$admin")" || {
      admin="$(admin_login)" || true
      item="$(api GET "/admin/work-items/$id" "$admin")" || die "cannot read crawl $id: $item"
    }
  done
  [ "$status" = Succeeded ] || die "crawl $id $status: $(jq -r '.error // "no error recorded"' <<<"$item")"
  say "crawled: $status"
}

up() {
  env_file
  pull "${DEVICE_API_IMAGE:-}"
  library
  stack "${DEVICE_API_IMAGE:-}"
  setup
  announce
}

# show <url>: the URL to open, the logins and the checklist.
show() {
  cat <<EOF

Anichron testbed: $1
  admin  $admin_passphrase
  mira   $mira_passphrase
  alice  $alice_passphrase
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
  rm -rf "$testbed/stash" "$testbed/.stamp" "$testbed/.scenarios" "$knobs"
  up
}

reload() {
  existing
  local image
  image="$(api_image)"
  pull "$image"
  stack "$image"
  setup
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

# sql <value> [since] < statement: runs the statement on the testbed's database, the value bound as
# :'name' and since as :'since'; prints the row it selects.
sql() {
  compose exec -T anichron-db psql -X -q -v ON_ERROR_STOP=1 -tA -F ' ' -U anichron_device -d anichron -v name="$1" -v since="${2:-}"
}

# change <value> <message when nothing matches> < statement: the statement selects how many rows it
# matched and how many it changed; prints the second.
change() {
  local matched changed
  read -r matched changed < <(sql "$1") || die "cannot reach the testbed's database"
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
WHERE "Kind" = :'name' AND "RequestedAt" >= :'since'::timestamptz;
SQL
    ) || die "cannot reach the testbed's database"
    [ "${queued:-0}" -gt 0 ] && break
    [ "$tries" -lt "$due_tries" ] || die "$1 was not queued after the backdate: the scheduler's due rule no longer matches it, or one was already queued"
    sleep 2
  done
  say "$1 is queued ($backdated finished items backdated)"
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

scenario() {
  existing
  generator scenario "$1" | sed 's/^/testbed: /'
  crawl
}

# arity <command>: how many arguments the command takes; a scenario takes none.
arity() {
  case "$1" in
    logs) echo 2 ;;
    expire-session | due) echo 1 ;;
    *) echo 0 ;;
  esac
}

# The commands a check in tools/hands-on/checks.json may run.
checkable=(fast normal expire-session unlock due delete)

# arities [command]...: each command's number of arguments, as one JSON object: every command a check may
# run, or the ones named, failing on a name a check may not run.
arities() {
  local name
  [ $# -gt 0 ] || set -- "${checkable[@]}"
  for name in "$@"; do
    grep -qxF -- "$name" < <(printf '%s\n' "${checkable[@]}") || { echo "not a command a check may run: $name" >&2; exit 2; }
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
  arities) arities "${@:2}" ;;
  -h | --help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
  *)
    build_image
    names="$(scenarios)"
    if ! jq -e --arg s "$1" 'index($s)' <<<"$names" >/dev/null; then
      echo "usage: scripts/testbed.sh [reset | reload | pull | crawl | down | fast | normal | status | phone | logs <since> <until> | expire-session <user> | unlock | due <kind> | <scenario>]; scenarios: $(jq -r 'join(", ")' <<<"$names")" >&2
      exit 2
    fi
    scenario "$1"
    ;;
esac
