#!/usr/bin/env bash
# Usage: scripts/migrate-passphrase.sh [--env-file <file>]... <compose-file>
#
# Prints the temporary password that the compose project's anichron-migrate
# logged last (TemporaryPasswordLog, src/Anichron.API/Services): the first
# admin's from the seed. An ADMIN_RESET is a one-shot `docker compose run --rm`,
# which prints its password itself and leaves no log here. Each --env-file goes
# to docker compose, for a compose file whose variables live in env files.
#
# Exit: 0 printed; 1 no such line, or docker failed; 2 usage.
set -euo pipefail

usage() {
  echo "usage: scripts/migrate-passphrase.sh [--env-file <file>]... <compose-file>" >&2
  exit 2
}

env_files=()
while [ $# -gt 0 ] && [ "$1" = --env-file ]; do
  [ $# -ge 2 ] || usage
  env_files+=(--env-file "$2")
  shift 2
done
[ $# -eq 1 ] || usage

logs=$(docker compose "${env_files[@]}" -f "$1" logs --no-color --no-log-prefix anichron-migrate) || exit 1
passphrase=$(printf '%s\n' "$logs" \
  | sed -n "s/.*Temporary password for admin '[^']*': \([a-z][a-z-]*\) .*/\1/p" \
  | tail -n 1)

if [ -z "$passphrase" ]; then
  echo "anichron-migrate logged no temporary password ($1)" >&2
  exit 1
fi
printf '%s\n' "$passphrase"
