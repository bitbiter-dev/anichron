#!/usr/bin/env bash
# Usage: scripts/release-stack.sh start <version> | stop
#
# The last look at a release's images (docs/releasing.md): Docker Hub's
# anichron-api and anichron-worker at <version>, a tag such as sha-<hash>, in
# the throwaway stack src/docker-compose.release.yml.
#
# `start` removes what an earlier run left, makes secrets for this run alone
# (src/.env is not read), pulls, and returns once
#   1. anichron-migrate exited 0, the API is healthy and the Worker runs;
#   2. the Worker's crawl finished and its photos have thumbnails.
# Then it signs in as the admin and changes the temporary password, so nobody
# has to. It prints the URL, the user and the new password, copies the password
# to the clipboard and opens the URL (pbcopy and open, on a Mac). When a step
# fails or takes too long, it prints the end of the failing service's log and
# leaves the stack for a look; `stop` removes it with its volumes, and does
# nothing when there is none.
#
# The Docker Hub namespace is $DOCKERHUB_USERNAME, or else the repository
# variable of that name (gh). Needs docker, curl, jq and openssl.
# With ANICHRON_COLOR set, errors are red and warnings yellow.
#
# Exit: 0 up, or removed; 1 a step failed; 2 usage.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
file="$root/src/docker-compose.release.yml"

paint() { if [ -n "${ANICHRON_COLOR:-}" ]; then printf '\033[%sm%s\033[0m\n' "$1" "$2"; else printf '%s\n' "$2"; fi; }
say() { paint 31 "release-stack: $*" >&2; }
die() { say "$*"; exit 1; }
usage() { echo 'usage: scripts/release-stack.sh start <version> | stop' >&2; exit 2; }

compose() { docker compose --progress quiet --env-file /dev/null -f "$file" "$@"; }

# left: the containers, volumes and networks of an earlier run.
left() {
  local label='label=com.docker.compose.project=anichron-release'
  docker ps --all --quiet --filter "$label" && docker volume ls --quiet --filter "$label" && docker network ls --quiet --filter "$label"
}

stop() {
  local found
  found=$(left) || die 'cannot remove the stack'
  [ -z "$found" ] || docker compose --progress quiet --project-name anichron-release down --volumes --remove-orphans >&2 || die 'cannot remove the stack'
}

query() { compose exec -T anichron-db psql -X -q -v ON_ERROR_STOP=1 -tA -U anichron_admin -d anichron -c "$1"; }

# failing: the service that exited with an error or is unhealthy, or else the one not running.
failing() {
  compose ps --all --format json | jq -rs '
    ([.[] | select((.State == "exited" and .ExitCode != 0) or .Health == "unhealthy")]
      + [.[] | select(.State != "running" and .Service != "anichron-migrate")])[0].Service // empty'
}

# fail <reason> [service]: the service is the failing one, or else [service].
fail() {
  local service
  service=$(failing) || service=''
  service="${service:-${2:-}}"
  if [ -n "$service" ]; then
    say "the end of $service's log:"
    compose logs --no-color --no-log-prefix --tail 40 "$service" >&2 || true
  fi
  die "$1"
}

# post <url> [option...]: the API's answer to the JSON on stdin.
post() { curl --silent --show-error --fail --max-time 30 --header 'Content-Type: application/json' --data-binary @- "${@:2}" "$1"; }

start() {
  local namespace="${DOCKERHUB_USERNAME:-}" passphrase fresh port api token answer crawl thumbnails tries=90
  [ -n "$namespace" ] || namespace=$(cd "$root" && gh variable get DOCKERHUB_USERNAME) || die 'cannot read the repository variable DOCKERHUB_USERNAME'
  export DOCKERHUB_USERNAME="$namespace" ANICHRON_VERSION="$1" TZ=UTC
  DB_PW=$(openssl rand -hex 24)
  DB_RUNTIME_PW=$(openssl rand -hex 24)
  JWT_SECRET=$(openssl rand -hex 32)
  export DB_PW DB_RUNTIME_PW JWT_SECRET BASE_PATH='' RENDER_GID='' WORKER_USER=''

  stop
  compose pull >&2 || die "cannot pull the images at $1"
  compose up --detach --wait --wait-timeout 300 >&2 || fail 'the stack did not start'

  while true; do
    answer=$(query "select
      (select \"Status\" from \"WorkItems\" where \"Kind\" = 'Crawl' order by \"RequestedAt\" limit 1),
      (select count(*) from \"ProxyFiles\" where \"ProxyType\" = 'Thumbnail')") || fail 'cannot read the database' anichron-db
    IFS='|' read -r crawl thumbnails <<<"$answer"
    [ "$crawl" != Succeeded ] || [ "$thumbnails" -eq 0 ] || break
    [ "$crawl" != Failed ] || fail 'the crawl of the photos failed' anichron-worker
    [ -n "$(compose ps --quiet --status running anichron-worker)" ] || fail 'the Worker stopped' anichron-worker
    tries=$((tries - 1))
    [ "$tries" -gt 0 ] || fail 'the Worker took in no photos in time' anichron-worker
    sleep 2
  done

  passphrase=$("$root/scripts/migrate-passphrase.sh" --env-file /dev/null "$file") || die 'cannot read the temporary password'
  port=$(compose port anichron-api 8080) || die 'cannot read the port of the API'
  port="${port##*:}"
  api="http://127.0.0.1:$port/api/v1"
  fresh=$(openssl rand -hex 16)
  token=$(jq -n --arg password "$passphrase" '{usernameOrEmail: "admin", password: $password}' \
    | post "$api/auth/login/mobile" | jq -er .accessToken) || fail 'cannot sign in' anichron-api
  jq -n --arg old "$passphrase" --arg new "$fresh" '{currentPassword: $old, newPassword: $new}' \
    | post "$api/users/me/password" --header "Authorization: Bearer $token" >/dev/null || fail 'cannot change the temporary password' anichron-api

  printf 'URL:      http://localhost:%s\nUser:     admin\nPassword: %s\n' "$port" "$fresh"
  if printf %s "$fresh" | pbcopy 2>/dev/null; then echo 'The password is on your clipboard.'; else paint 33 'Copy the password yourself: the clipboard did not take it.'; fi
  if open "http://localhost:$port" 2>/dev/null; then echo 'The site opens in your browser.'; else paint 33 'Open the URL yourself: no browser opened.'; fi
}

case "$#:${1:-}" in
  1:-h|1:--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0" ;;
  2:start) [[ "$2" =~ ^[a-z0-9][a-z0-9.-]*$ ]] || usage; start "$2" ;;
  1:stop) stop ;;
  *) usage ;;
esac
