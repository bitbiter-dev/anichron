#!/usr/bin/env bash
# Usage: scripts/testbed.sh [reset | crawl | <scenario>]
#
# The device compose (src/docker-compose.device.yml) on a made-up library,
# ready to use (tools/media/README.md). A plain run skips each step already
# done:
#   1. pulls the edge images (the Worker and the database only when
#      DEVICE_API_IMAGE names another API image);
#   2. creates testbed/.env once: a random JWT secret and the host's TZ;
#   3. builds the generator image (tools/media/Dockerfile);
#   4. generates the library when testbed/.stamp differs from the generator,
#      in place, and rewrites testbed/CHECKLIST.md every run;
#   5. starts the containers;
#   6. changes the bootstrap admin's passphrase, creates mira and alice with
#      their storage configs, and gives them the passphrases below;
#   7. runs `tailscale serve` when Tailscale is installed;
#   8. prints the URL, the logins and the checklist.
# A plain run never undoes a scenario. `reset` wipes the database, the proxies
# and the library, then does a plain run. A scenario changes the library on
# disk, runs mira's crawl at once and prints where to look; `crawl` only runs
# the crawl. Either moves the last crawl's finish back past its interval in
# the database, so the scheduler starts the next one. DEVICE_PORT moves the
# API's loopback port (default 8090).
#
# Exit: 0 done; 1 a step failed, the reason on stderr; 2 usage.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
testbed="$root/testbed"
media="$root/tools/media"
port="${DEVICE_PORT:-8090}"
local_url="http://127.0.0.1:$port"
base="$local_url/api/v1"
image="anichron-media"

bootstrap_passphrase="device bootstrap passphrase"
admin_passphrase="admin testbed passphrase"
mira_passphrase="mira testbed passphrase"
alice_passphrase="alice testbed passphrase"

compose() {
  docker compose -f "$root/src/docker-compose.device.yml" "$@" 2> >(grep -v 'variable is not set' >&2)
}

say() { printf 'testbed: %s\n' "$*"; }
die() { printf 'testbed: %s\n' "$*" >&2; exit 1; }

generator() {
  docker run --rm --user "$(id -u):$(id -g)" --env-file "$testbed/.env" \
    -v "$media:/tools:ro" -v "$testbed:/testbed" "$image" python /tools/testbed.py "$@"
}

stamp() {
  (cd "$media" && find . -type f ! -path '*/__pycache__/*' | LC_ALL=C sort | xargs shasum -a 256) | shasum -a 256 | cut -d' ' -f1
}

pull() {
  if [ -n "${DEVICE_API_IMAGE:-}" ]; then
    compose pull --quiet anichron-db anichron-worker
  else
    compose pull --quiet
  fi
}

env_file() {
  [ -f "$testbed/.env" ] && return
  local zone
  zone="$(readlink /etc/localtime | sed 's#.*/zoneinfo/##')"
  mkdir -p "$testbed"
  (umask 077 && printf 'TZ=%s\nJwt__Secret=%s\n' "${zone:-UTC}" "$(openssl rand -base64 48 | tr -d '\n')" >"$testbed/.env")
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

user() {
  local admin="$1" name="$2" passphrase="$3" id temporary=""
  id="$(api GET /users "$admin" | jq -r --arg n "$name" '.[] | select(.username == $n) | .id')"
  if [ -z "$id" ]; then
    local created
    created="$(api POST /users "$admin" "$(jq -nc --arg n "$name" '{username: $n, email: ($n + "@example.com")}')")" \
      || die "cannot create $name"
    id="$(jq -r .id <<<"$created")"
    temporary="$(jq -r .temporaryPassword <<<"$created")"
    say "created $name"
  fi
  if ! api GET "/users/$id/storage-configs" "$admin" | jq -e --arg r "/data/originals/$name" '.[] | select(.rootPath == $r)' >/dev/null; then
    api POST "/users/$id/storage-configs" "$admin" "$(jq -nc --arg r "/data/originals/$name" '{rootPath: $r}')" >/dev/null \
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

setup() {
  local admin
  admin="$(login admin "$admin_passphrase")" || true
  if [ -z "$admin" ]; then
    change_passphrase admin "$bootstrap_passphrase" "$admin_passphrase"
    say "set the admin's passphrase"
    admin="$(login admin "$admin_passphrase")" || true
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
  local cli
  cli="$(tailscale_cli)" || true
  if [ -z "$cli" ]; then
    printf '%s\n' "$local_url"
    return
  fi
  "$cli" serve --bg "$local_url" >/dev/null || die "tailscale serve failed"
  printf 'https://%s\n' "$("$cli" status --json | jq -r '.Self.DNSName | rtrimstr(".")')"
}

sql() {
  compose exec -T anichron-db psql -U anichron_device -d anichron -At -c "$1"
}

# crawl: runs mira's crawl now and waits for it to finish.
crawl() {
  local mira="(select \"Id\"::text from \"StorageConfigs\" where \"RootPath\" = '/data/originals/mira')"
  local crawls="from \"WorkItems\" where \"Kind\" = 'Crawl' and \"Payload\"->>'storageConfigId' = $mira"
  local before
  until [ "$(sql "select count(*) $crawls and \"FinishedAt\" is null")" = 0 ]; do sleep 2; done
  before="$(sql "select count(*) $crawls")"
  sql "update \"WorkItems\" set \"FinishedAt\" = \"FinishedAt\" - interval '1 day'
       where \"Id\" = (select \"Id\" $crawls order by \"FinishedAt\" desc limit 1)" >/dev/null
  say "crawling mira's library"
  until [ "$(sql "select count(*) $crawls and \"FinishedAt\" is not null")" -gt "$before" ]; do sleep 2; done
  say "crawled: $(sql "select \"Status\" $crawls order by \"RequestedAt\" desc limit 1")"
}

up() {
  pull
  env_file
  library
  compose up --detach --wait --quiet-pull
  setup
  local url
  url="$(serve)"
  cat <<EOF

Anichron testbed: $url
  admin  $admin_passphrase
  mira   $mira_passphrase
  alice  $alice_passphrase
Checklist: $testbed/CHECKLIST.md
EOF
}

reset() {
  compose down --volumes
  [ -d "$testbed" ] && chmod -R u+rwX "$testbed"
  rm -rf "$testbed/mira" "$testbed/alice" "$testbed/stash" "$testbed/.stamp"
  up
}

scenario() {
  [ -f "$testbed/.env" ] && [ -d "$testbed/mira" ] || die "no testbed yet: run scripts/testbed.sh first"
  generator scenario "$1" | sed 's/^/testbed: /'
  crawl
}

case "${1:-}" in
  "") up ;;
  reset) [ $# -eq 1 ] || exit 2; reset ;;
  crawl) [ $# -eq 1 ] || exit 2; crawl ;;
  -h | --help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
  *)
    [ $# -eq 1 ] || exit 2
    build_image
    names="$(scenarios)"
    if ! jq -e --arg s "$1" 'index($s)' <<<"$names" >/dev/null; then
      echo "usage: scripts/testbed.sh [reset | crawl | <scenario>]; scenarios: $(jq -r 'join(", ")' <<<"$names")" >&2
      exit 2
    fi
    scenario "$1"
    ;;
esac
