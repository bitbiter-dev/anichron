#!/usr/bin/env bash
# Usage: scripts/migrate-passphrase.sh <compose-file>
#
# Prints the temporary password that the compose project's anichron-migrate
# logged last: the first admin's from the seed, or one from an ADMIN_RESET run.
# Its log keeps every run of a reused container, so the last line wins. The
# line is TemporaryPasswordLog's (src/Anichron.API/Services).
#
# Exit: 0 printed; 1 no such line, or docker failed; 2 usage.
set -euo pipefail

if [ $# -ne 1 ]; then
  echo "usage: scripts/migrate-passphrase.sh <compose-file>" >&2
  exit 2
fi

logs=$(docker compose -f "$1" logs --no-color --no-log-prefix anichron-migrate) || exit 1
passphrase=$(printf '%s\n' "$logs" \
  | sed -n "s/.*Temporary password for admin '[^']*': \([a-z][a-z-]*\) .*/\1/p" \
  | tail -n 1)

if [ -z "$passphrase" ]; then
  echo "anichron-migrate logged no temporary password ($1)" >&2
  exit 1
fi
printf '%s\n' "$passphrase"
