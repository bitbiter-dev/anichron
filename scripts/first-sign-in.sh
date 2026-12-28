#!/usr/bin/env bash
# Usage: scripts/first-sign-in.sh [--env-file <file>]... <compose-file> <api-url> < new-passphrase
#
# Signs in to a fresh stack as the admin, with the temporary passphrase that
# scripts/migrate-passphrase.sh reads from the compose project's log, and
# changes it to the one on stdin. <api-url> is the API's address on this
# machine, up to /api/v1; its certificate is not checked. A 429 waits a minute
# and tries again. The passphrases are on no command line.
#
# Exit: 0 changed, printing nothing; 1 a step failed, its reason on stderr;
# 2 usage.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

die() { echo "$*" >&2; exit 1; }
usage() { echo 'usage: scripts/first-sign-in.sh [--env-file <file>]... <compose-file> <api-url> < new-passphrase' >&2; exit 2; }

env_files=()
while [ $# -gt 0 ] && [ "$1" = --env-file ]; do
  [ $# -ge 2 ] || usage
  env_files+=(--env-file "$2")
  shift 2
done
[ $# -eq 2 ] || usage
file="$1" api="$2"

new=$(cat)
[ -n "$new" ] || usage

# post <path> [token]: the API's answer to the JSON on stdin; fails on an error status.
post() {
  local body answer status
  local args=(--silent --show-error --insecure --max-time 30 --header 'Content-Type: application/json' --data-binary @- --write-out '\n%{http_code}')
  [ -z "${2:-}" ] || args+=(--header "Authorization: Bearer $2")
  body=$(cat)
  while :; do
    answer=$(curl "${args[@]}" "$api$1" <<<"$body") || return 1
    status="${answer##*$'\n'}"
    [ "$status" = 429 ] || break
    echo 'rate limited; waiting a minute' >&2
    sleep 60
  done
  printf '%s' "${answer%$'\n'*}"
  [ "${status:0:1}" = 2 ]
}

temporary=$("$root/scripts/migrate-passphrase.sh" "${env_files[@]}" "$file") || die "cannot read the admin's temporary passphrase"
token=$(printf %s "$temporary" | jq -Rsc '{usernameOrEmail: "admin", password: .}' \
  | post /auth/login/mobile | jq -er .accessToken) || die 'cannot sign in as the admin'
printf '%s\n%s' "$temporary" "$new" | jq -Rsc 'split("\n") | {currentPassword: .[0], newPassword: .[1]}' \
  | post /users/me/password "$token" >/dev/null || die "cannot change the admin's temporary passphrase"
