#!/usr/bin/env bash
# Usage: scripts/testbed.sh [<command> [<argument>]... | <scenario>]
# The commands and their arguments: `commands` below, which --help prints.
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
# scenario's folder continues from it. `crawl` only runs the crawl. Either
# queues it as the admin and waits up to crawl_deadline for it. `down` stops
# the containers, keeping the database and the library, and ends
# `tailscale serve`. DEVICE_PORT moves the API's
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
#                            does passphrases.
#   scratch                  deletes the user scratch, once no work runs on it, and
#                            leaves testbed/scratch and testbed/scratch-2 empty.
#   scratch-user             does scratch, then makes the user scratch, with a
#                            passphrase it prints and no folder.
#   scratch-folder           does scratch-user and adds testbed/scratch as its folder.
#   scratch-folders          does scratch-folder and adds testbed/scratch-2 as well.
#   passphrases              sets the passphrases below where sign-in fails.
#   hide <user> <count>      hides that many of the user's shown memories, now, from
#                            outside features/.
#   unhide <user>            shows all the user's hidden memories again.
#   age-hides <user> <days>  moves the user's hides that many days back.
#   unsee <user>             marks every day unseen.
#   unvisit <user>           forgets the visits of the library's lists.
#   default-settings <user>  puts the user's settings back to a new user's.
#   failed-run               marks the last succeeded work item as failed, with an error.
#   new-version              makes the running API serve a changed service worker, which
#                            the app takes for a new version, until it is recreated.
#   outage <seconds>         stops the API and returns; the API starts again after
#                            the seconds, or at `outage-end`. Another `outage`
#                            starts the time again.
#   outage-end               starts the API; does nothing without an outage.
#
# The storage-failure drill (`nas`, `count`, `stage-video` and nora's step):
# scripts/testbed-nas.sh.
#
# For scripts/hands-on.sh: `cases` prints the checklist's case ids and `arities`
# the commands a step may run, both without the generator image. `links <case>...`,
# on a running testbed, does step 7 again and prints each case's links and what they
# show, from testbed/CHECKLIST.md, and a single link's QR code when qrencode is installed.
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
scratch_passphrase="scratch testbed passphrase"
crawl_deadline=600
nas_root=/data/originals/nas
migrate_tail=30
due_tries=30
# The first request to a new Tailscale name waits for its certificate.
health_timeout=30
knobs="$testbed/knobs.env"
outage_timer="$testbed/.outage"
# The ids of mira's storage configs, one per database, whose crawl has read what the scenarios last changed.
crawled="$testbed/.crawled"
# 0.0007 days: about a minute. The lease and the cancel grace: within WorkerSettings.Validate's bounds.
fast_knobs=(
  Jwt__AccessTokenMinutes=0.25
  Worker__IngestionRetryMaxDays=0.0007
  Worker__WorkLeaseSeconds=15
  Worker__WorkCancelGraceSeconds=5
  Worker__WorkItemRetentionDays=0.0007
  RateLimit__RefreshPermitLimit=1000
)

# The commands. A step in tools/hands-on/areas/ may run those of `check`, and every scenario.
commands=(
  '-     reset'
  '-     reload'
  '-     pull'
  '-     down'
  'check fast'
  'check normal'
  'check crawl'
  '-     status'
  '-     phone'
  '-     logs <since> <until>'
  'check expire-session <user>'
  'check unlock'
  'check due <kind>'
  '-     baseline'
  'check scratch'
  'check scratch-user'
  'check scratch-folder'
  'check scratch-folders'
  'check passphrases'
  'check hide <user> <count>'
  'check unhide <user>'
  'check age-hides <user> <days>'
  'check unsee <user>'
  'check unvisit <user>'
  'check default-settings <user>'
  'check failed-run'
  'check new-version'
  'check outage <seconds>'
  'check outage-end'
  '-     nas <dir>'
  'check count <user>'
  'check stage-video <user>'
  '-     cases'
  '-     arities [command]...'
  '-     links <case>...'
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

# own_proxies: gives the proxies volume in use to the user the Worker runs as, as
# docs/self-hosting.md, "Storage", does. An empty volume takes the image's owner again with every
# new container, so it gets a hash folder first.
own_proxies() {
  compose run --rm --no-deps -T --quiet-pull --user root --cap-add CHOWN --cap-add DAC_OVERRIDE --entrypoint sh anichron-worker \
    -c 'mkdir -p /data/proxies/00 && chown -R "${WORKER_RUN_AS:-$APP_UID:$APP_UID}" /data/proxies'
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

# pull_stack_images [API image]: every image, but the API's when another image than edge is given.
pull_stack_images() {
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

pull() {
  local image edge api=null
  image="$(api_image)"
  edge="$(image_of anichron-api)"
  pull_stack_images "$image"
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
    rm -f "$crawled"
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

# account <admin token> <name> <passphrase>: makes the user when missing, and sets the passphrase where sign-in fails.
account() {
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
  [ -n "$(login "$name" "$passphrase")" ] && return
  if [ -z "$temporary" ]; then
    temporary="$(api POST "/users/$id/password-reset" "$admin" | jq -r .temporaryPassword)" || die "cannot reset $name's passphrase"
  fi
  change_passphrase "$name" "$temporary" "$passphrase"
  say "set $name's passphrase"
}

# folder <admin token> <name>: adds the user's storage config at their root when missing.
folder() {
  local admin="$1" name="$2" root="${3:-$2}" id
  id="$(user_id "$admin" "$name")"
  [ -z "$(storage_config "$admin" "$id" "$root")" ] || return 0
  api POST /admin/storage-configs "$admin" "$(jq -nc --arg u "$id" --arg r "$(root_of "$root")" '{userId: $u, rootPath: $r}')" >/dev/null \
    || die "cannot add $name's storage config"
  say "added $name's storage config"
}

user() {
  account "$@"
  folder "$1" "$2"
}

admin_login() {
  login admin "$admin_passphrase"
}

# need_admin: the admin's token.
need_admin() {
  local admin
  admin="$(admin_login)" || true
  [ -n "$admin" ] || die "cannot sign in as the admin: run scripts/testbed.sh first"
  printf '%s\n' "$admin"
}

# config_of <admin token> <user>: the id of the user's config at their root.
config_of() {
  local config
  config="$(storage_config "$1" "$(user_id "$1" "$2")" "$2")"
  [ -n "$config" ] || die "$2 has no storage config: run scripts/testbed.sh first"
  printf '%s\n' "$config"
}

# mira_config: the id of mira's storage config in the database in use.
mira_config() {
  local admin
  admin="$(need_admin)" || exit
  config_of "$admin" mira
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
# the seconds for it to finish. A crawl already queued is the one it waits on. Sets crawl_skipped to why it
# looked for no missing files (MissingFileSkip): empty when it read the whole library.
crawl_of() {
  local name="$1" limit="$2" admin config item id status deadline=$((SECONDS + $2))
  admin="$(need_admin)" || exit
  config="$(config_of "$admin" "$name")" || exit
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
  crawl_skipped="$(jq -r '.result.reconciliation.skippedBecause // empty' <<<"$item")"
  say "crawled: $status"
}

# crawl: mira's crawl, waiting up to crawl_deadline seconds.
crawl() {
  crawl_of mira "$crawl_deadline"
}

up() {
  env_file
  pull_stack_images "${DEVICE_API_IMAGE:-}"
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
  qr "$1"
}

# qr <url>: its QR code, when qrencode is installed.
qr() {
  if command -v qrencode >/dev/null; then
    qrencode -t ANSIUTF8 "$1"
  fi
}

announce() {
  local url
  url="$(serve)"
  show "$url"
}

# running_url: the URL to open the running API at.
running_url() {
  local running
  need_api
  running="$(running_port)" || exit
  local_url="http://127.0.0.1:$running"
  serve
}

phone() {
  local url
  url="$(running_url)"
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
  rm -rf "$testbed/stash" "$testbed/.stamp" "$testbed/.scenarios" "$crawled" "$knobs" "$testbed"/.count-*.json "$nora_crawled"
  up
}

reload() {
  existing
  local image
  image="$(api_image)"
  pull_stack_images "$image"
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
  admin="$(need_admin)" || exit
  id="$(user_id "$admin" scratch)"
  if [ -n "$id" ]; then
    until answer="$(api DELETE "/users/$id" "$admin")"; do
      [ "$(jq -r '.code // empty' <<<"$answer")" = user_work_running ] || die "cannot delete the user scratch: $answer"
      [ "$SECONDS" -lt "$deadline" ] || die "work still runs on scratch after ${crawl_deadline}s"
      sleep 2
    done
    say "deleted the user scratch"
  fi
  mkdir -p "$testbed/scratch" "$testbed/scratch-2"
  find "$testbed/scratch" "$testbed/scratch-2" -mindepth 1 -delete
  say "testbed/scratch and testbed/scratch-2 are empty"
}

scratch_user() {
  local admin
  scratch
  admin="$(need_admin)" || exit
  account "$admin" scratch "$scratch_passphrase"
  say "scratch's passphrase is: $scratch_passphrase"
}

scratch_folder() {
  local admin
  scratch_user
  admin="$(need_admin)" || exit
  folder "$admin" scratch
}

scratch_folders() {
  local admin
  scratch_folder
  admin="$(need_admin)" || exit
  folder "$admin" scratch scratch-2
}

passphrases() {
  existing
  setup
}

failed_run() {
  change failed "no work item has succeeded yet" >/dev/null <<'SQL'
WITH failed AS (
  UPDATE "WorkItems" SET "Status" = 'Failed', "Error" = 'A made-up failure, for the hands-on checks'
  WHERE "Id" = (SELECT "Id" FROM "WorkItems" WHERE "Status" = 'Succeeded' ORDER BY "FinishedAt" DESC LIMIT 1)
  RETURNING 1)
SELECT count(*), count(*) FROM failed;
SQL
  say "the last succeeded work item now shows as failed"
}

new_version() {
  need_api
  compose exec -T --user 0 anichron-api \
    sh -c 'cd /app/wwwroot && rm -f sw.js.br sw.js.gz && echo "// $1" >>sw.js' sh "$(date -u +%s)" \
    || die "cannot change the service worker the API serves"
  say "the API serves a new version"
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
# (docs/architecture/ingestion.md). It crawls too when this database owes a crawl. Prints the generator's JSON.
prepare() {
  local config before known
  config="$(mira_config)" || exit
  known="$(cat "$crawled" 2>/dev/null)" || true
  : >"$crawled"
  before="$(generator prepare "$@")" || die "cannot put the scenarios' files back"
  [ "$(jq .changed <<<"$before")" = true ] || printf '%s\n' "$known" >"$crawled"
  if ! grep -qxF -- "$config" "$crawled"; then
    crawl >&2
    crawl >&2
    printf '%s\n' "$config" >>"$crawled"
  fi
  printf '%s\n' "$before"
}

scenario() {
  local before config
  existing
  before="$(prepare "$1")"
  before_state "$before"
  config="$(mira_config)" || exit
  : >"$crawled"
  generator scenario "$1" | sed 's/^/testbed: /'
  crawl
  printf '%s\n' "$config" >"$crawled"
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

cases() {
  names cases
}

# links <case>...: each case's links and what the checklist says they show, a line each.
links() {
  [ $# -gt 0 ] || misused 'links <case>...'
  local url name paths path shows urls=()
  existing
  url="$(running_url)"
  for name in "$@"; do
    paths="$(awk -F '`' -v name="$name" '$1 == "" && $2 == name { for (i = 4; i <= NF; i += 2) print $i }' "$testbed/CHECKLIST.md")"
    [ -n "$paths" ] || die "$name has no link in testbed/CHECKLIST.md"
    while read -r path; do
      urls+=("$url$path")
      printf '  %s  %s\n' "$name" "$url$path"
    done <<<"$paths"
    shows="$(awk -F '`' -v name="$name" '
      /^#/ { found = 0 }
      $1 == "" && $2 == name { found = 1 }
      found && sub(/^- \[ \] /, "    ")' "$testbed/CHECKLIST.md")"
    [ -n "$shows" ] || die "testbed/CHECKLIST.md doesn't say what $name shows"
    printf '%s\n' "$shows"
  done
  [ ${#urls[@]} -ne 1 ] || qr "${urls[0]}"
}

# find_command <name>: sets who ("check" or "-") and takes, its arguments' names, from `commands`; fails on a
# name it doesn't list.
find_command() {
  local entry name
  for entry in "${commands[@]}"; do
    read -r who name takes <<<"$entry"
    [ "$name" != "$1" ] || return 0
  done
  return 1
}

# usage: the ways to call the script, a line each.
usage() {
  local entry
  echo 'usage: scripts/testbed.sh'
  for entry in "${commands[@]}"; do
    read -r _ entry <<<"$entry"
    echo "       scripts/testbed.sh $entry"
  done
  echo '       scripts/testbed.sh <scenario>'
}

# arities [command]...: each command's number of arguments, as one JSON object: every command a step may
# run, or the ones named, failing on a name a step may not run.
arities() {
  local name entry scenarios known=()
  for entry in "${commands[@]}"; do
    read -r who name _ <<<"$entry"
    [ "$who" != check ] || known+=("$name")
  done
  scenarios="$(names scenarios | jq -r '.[]')"
  mapfile -t -O "${#known[@]}" known <<<"$scenarios"
  [ $# -gt 0 ] || set -- "${known[@]}"
  for name in "$@"; do
    grep -qxF -- "$name" <<<"$(printf '%s\n' "${known[@]}")" || { echo "not a command a step may run: $name" >&2; exit 2; }
  done
  for name in "$@"; do
    find_command "$name" || takes=''
    jq -n --arg name "$name" --argjson arity "$(wc -w <<<"$takes")" '{($name): $arity}'
  done | jq -cs 'add // {}'
}

# misused <command and its arguments' names>: exits with a usage error, saying how the command is called.
misused() {
  echo "usage: scripts/testbed.sh $1" >&2
  exit 2
}

source "$root/scripts/testbed-nas.sh"

if [ $# -eq 0 ]; then
  up
elif [ "$1" = -h ] || [ "$1" = --help ]; then
  usage
  for file in "$0" "$root/scripts/testbed-nas.sh"; do
    echo
    sed -n '2,/^[^#]/{/^#/!d;s/^# \{0,1\}//;p;}' "$file"
  done
elif find_command "$1"; then
  [[ "$takes" == *... ]] || [ $# -eq $((1 + $(wc -w <<<"$takes"))) ] || misused "$1${takes:+ $takes}"
  "${1//-/_}" "${@:2}"
else
  scenarios="$(names scenarios)"
  if ! jq -e --arg s "$1" 'index($s)' <<<"$scenarios" >/dev/null; then
    { usage; echo "scenarios: $(jq -r 'join(", ")' <<<"$scenarios")"; } >&2
    exit 2
  fi
  [ $# -eq 1 ] || misused "$1"
  build_image
  scenario "$1"
fi
