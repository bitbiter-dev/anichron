#!/usr/bin/env bash
# Usage: scripts/worker-user-check.sh <api-image> <worker-image>
#
# Runs <worker-image> as a uid that is not its image's own, with <api-image>,
# images already built from this checkout (the CI job `Upgrade` builds them; a
# local run builds them first, `docs/development.md`, "Build the images"):
#   1. As root, the Worker refuses to start, naming WORKER_RUN_AS.
#   2. The E2E stack (src/docker-compose.e2e.yml) starts as the compose project
#      anichron-worker-user on https://localhost:8445, with E2E_WORKER_RUN_AS set
#      and two more storage roots, each a volume holding a copy of the E2E
#      library: `own`, which only that uid may read, and `refused`, which only a
#      third uid may. The command of docs/self-hosting.md, "Storage", gives the
#      Worker the proxies volume (scripts/doc-commands.sh), which holds a
#      folder private to another uid: an empty volume takes the image's owner
#      again with every new container.
#   3. The crawl of `refused` fails, and the admin work queue's message names
#      the folder, the uid and the doc's section.
#   4. After it the same Worker crawls `own` with no file failed, and the API,
#      as its own uid, serves a proxy that crawl made.
#   5. The stack logged no error that scripts/stack-errors.json does not allow in
#      the run `worker-user` (scripts/stack-errors.sh).
#
# Exit: 0 passed; 1 a check failed, or a step before it, the reason and the
# stack's log on stderr; 2 usage.
set -euo pipefail

if [ "$#" -ne 2 ]; then
  sed -n '2p' "$0" | sed 's/^# //' >&2
  exit 2
fi

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
source "$root/scripts/doc-commands.sh"
stack="$root/src/docker-compose.e2e.yml"
uid=4242
run_as="$uid:4243"
stranger=4300:4300
port=8445
api_url="https://localhost:$port/api/v1"
deadline=120
passphrase='worker user check passphrase'

export COMPOSE_PROJECT_NAME=anichron-worker-user E2E_PORT=$port E2E_API_IMAGE="$1" E2E_WORKER_IMAGE="$2" E2E_WORKER_RUN_AS="$run_as"

work=$(mktemp -d "${TMPDIR:-/tmp}/worker-user-check.XXXXXXXX")
override="$work/roots.yml"
started=false

say() { printf 'worker-user-check: %s\n' "$*" >&2; }
compose() { docker compose -f "$stack" -f "$override" "$@"; }
remove_stack() { compose --profile prepare down --volumes --remove-orphans >/dev/null 2>&1 || true; }

die() {
  if $started; then compose logs --no-color >&2 || true; fi
  say "$*"
  exit 1
}

clean_up() {
  if $started; then remove_stack; fi
  rm -rf "$work"
}
trap clean_up EXIT

cat >"$override" <<YAML
services:
  anichron-api:
    volumes: &roots
      - own:/data/originals/own:ro
      - refused:/data/originals/refused:ro
  anichron-worker:
    volumes: *roots
  prepare:
    profiles: [prepare]
    image: "$2"
    user: root
    entrypoint: ["sh", "-euc"]
    command:
      - |
        cp /library/* /own/
        cp /library/* /refused/
        chown -R $run_as /own
        chown -R $stranger /refused
        chmod -R u=rwX,go= /own /refused
        mkdir -p /proxies/00
        chown $stranger /proxies/00 /proxies
        chmod 700 /proxies/00
    volumes:
      - $root/src/Anichron.UI/e2e/media/mira:/library:ro
      - own:/own
      - refused:/refused
      - proxies:/proxies
volumes:
  own:
  refused:
YAML

# api <method> <path> [token] [json]: the body on stdout; fails on an error status.
api() {
  local args=(-fsSk -X "$1" -H 'Content-Type: application/json')
  [ -z "${3:-}" ] || args+=(-H "Authorization: Bearer $3")
  [ -z "${4:-}" ] || args+=(--data "$4")
  curl "${args[@]}" "$api_url$2"
}

# crawl_of <token> <user id> <root>: adds the storage config and prints its first finished crawl.
crawl_of() {
  local config crawl end=$((SECONDS + deadline))
  config=$(api POST /admin/storage-configs "$1" "$(jq -nc --arg u "$2" --arg r "$3" '{userId: $u, rootPath: $r}')" | jq -er .id) || return 1
  while [ "$SECONDS" -lt "$end" ]; do
    crawl=$(api GET '/admin/work-items?group=Finished&pageSize=200' "$1" \
      | jq -c --arg c "$config" '[.items[] | select(.kind == "Crawl" and .storageConfigId == $c)][0] // empty') || return 1
    if [ -n "$crawl" ]; then
      printf '%s\n' "$crawl"
      return
    fi
    sleep 1
  done
  return 1
}

say 'starting the Worker as root'
code=0
refusal=$(docker run --rm --user 0:0 "$2" 2>&1) || code=$?
[ "$code" -eq 1 ] && grep -qF WORKER_RUN_AS <<<"$refusal" \
  || die "as root the Worker did not refuse to start naming WORKER_RUN_AS (exit $code): $refusal"

say "starting the stack with the Worker as $run_as"
remove_stack
started=true
compose run --rm -T prepare >&2 || die 'the storage roots could not be made'
own_proxies=$(doc_command "$root/docs/self-hosting.md" own-proxies) \
  || die 'docs/self-hosting.md marks no single bash block `upgrade-check: own-proxies`'
run_against "$stack" "$override" "$own_proxies" >&2 || die "the doc's own-proxies failed"
compose up --detach --wait --quiet-pull >&2 || die 'the stack did not start'
[ "$(compose exec -T anichron-worker id -u)" = "$uid" ] || die "the Worker does not run as uid $uid"

printf %s "$passphrase" | "$root/scripts/first-sign-in.sh" "$stack" "$api_url" || die 'the first sign-in failed'
token=$(api POST /auth/login/mobile '' "$(jq -nc --arg p "$passphrase" '{usernameOrEmail: "admin", password: $p}')" | jq -er .accessToken) \
  || die 'the admin cannot sign in with the new password'
admin=$(api GET /users/me "$token" | jq -er .id) || die "the admin's id could not be read"

say 'crawling a root the Worker may not read'
crawl=$(crawl_of "$token" "$admin" /data/originals/refused) || die "no crawl of the refused root finished in $deadline s"
jq -e --arg uid "uid $uid," '.status == "Failed" and (.error | contains($uid) and contains("/data/originals/refused") and contains("docs/self-hosting.md, \"Storage\""))' \
  <<<"$crawl" >/dev/null || die "the refused root's crawl did not fail naming the folder, the uid and the doc: $crawl"

say 'crawling a root only the Worker may read'
crawl=$(crawl_of "$token" "$admin" /data/originals/own) || die "no crawl of the readable root finished in $deadline s"
jq -e '.status == "Succeeded" and .result.ingested > 0 and .result.failed == 0' <<<"$crawl" >/dev/null \
  || die "the readable root's crawl did not take in every file: $crawl"

asset=$(compose exec -T anichron-db sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -AtXc "$1"' sh \
  'SELECT "AssetId" FROM "ProxyFiles" WHERE "ProxyType" = '"'Thumbnail'"' LIMIT 1') || die 'psql could not read the proxies'
[ -n "$asset" ] || die 'the crawl made no thumbnail'
api GET "/proxies/$asset/thumbnail" "$token" >"$work/thumbnail" && [ -s "$work/thumbnail" ] \
  || die 'the API could not serve a proxy the Worker wrote'

"$root/scripts/stack-errors.sh" worker-user -f "$stack" -f "$override" >&2 \
  || die 'the stack logged an unexpected error, or its logs could not be read'

say "passed: the Worker runs as $run_as"
