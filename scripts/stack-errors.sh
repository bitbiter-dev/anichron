#!/usr/bin/env bash
# Usage: scripts/stack-errors.sh <run> <docker compose option>...
#        scripts/stack-errors.sh <run> --file <service> <log>
#
# Fails on an error in the logs of a stack's API, Worker and migration that
# scripts/stack-errors.json does not allow in <run>. The options lead docker
# compose to the stack (`-f src/docker-compose.e2e.yml`), whose run is over: the
# API and the Worker must still be running, and are stopped before their logs are
# read, so an error of their shutdown counts. With --file it reads
# one service's log from <log>, for a container that is gone.
#
# An error is an entry of the console logger at `fail` or `crit`, or what .NET
# prints when a process dies of an exception. Each is printed with its service.
#
# scripts/stack-errors.json: one object per error that a run causes
# by what it does, as narrow as it can be.
#   runs      the runs that cause it
#   services  the services that log it
#   category  the logger's category, whole
#   message   a regex the start of the entry's text must match, its exception
#             included, without the logger's indent
#   reason    what causes it
# What .NET prints of a dying process has no category, so nothing allows it.
#
# Exit: 0 no such error; 1 at least one, or a service that had died; 2 usage, a
# stack that could not be read or stopped, or a log that could not be
# read or holds no log entry, so nothing is known.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

usage() {
  sed -n '2,3p' "$0" | sed 's/^# //' >&2
  exit 2
}

unread() {
  printf 'stack-errors: %s\n' "$*" >&2
  exit 2
}

[ "$#" -ge 2 ] || usage
run="$1"
shift

work=$(mktemp -d "${TMPDIR:-/tmp}/stack-errors.XXXXXXXX") || unread 'no temporary folder'
trap 'rm -rf "$work"' EXIT

services=(anichron-migrate anichron-api anichron-worker)
found=0
if [ "$1" = --file ]; then
  [ "$#" -eq 3 ] || usage
  services=("$2")
  cp -- "$3" "$work/$2" || unread "$3 could not be read"
else
  running=$(docker compose "$@" ps --status running --services 2>"$work/docker.err") \
    || unread "docker could not list the running services: $(cat "$work/docker.err")"
  for service in anichron-api anichron-worker; do
    grep -qxF "$service" <<<"$running" || { echo "$service: died before the run was over"; found=1; }
  done
  docker compose "$@" stop anichron-api anichron-worker 2>"$work/docker.err" >&2 \
    || unread "docker could not stop the API and the Worker: $(cat "$work/docker.err")"
  for service in "${services[@]}"; do
    docker compose "$@" logs --no-color --no-log-prefix "$service" >"$work/$service" 2>"$work/docker.err" \
      || unread "docker could not read the log of $service: $(cat "$work/docker.err")"
  done
fi

for service in "${services[@]}"; do
  grep -qE '^(trce|dbug|info|warn|fail|crit): ' "$work/$service" || unread "the log of $service holds no log entry"
  errors=$(jq -Rnr --arg run "$run" --arg service "$service" --slurpfile allowed "$here/stack-errors.json" '
    def level: "^(trce|dbug|info|warn|fail|crit): ";
    def death: "^(Unhandled exception|Process terminated|Stack overflow|Fatal error)";
    def allows($entry):
      (.runs | index($run)) and (.services | index($service)) and .category == $entry.category
      and (.message as $message | $entry.text | test("^(?:" + $message + ")"));

    (reduce inputs as $line ({entries: [], open: false};
      if ($line | test(level)) then
        .open = ($line | test("^(fail|crit): "))
        | if .open then .entries += [{category: ($line | sub(level; "") | sub("\\[-?[0-9]+\\]$"; "")), lines: [$line]}] else . end
      elif ($line | test(death)) then
        .open = true | .entries += [{category: null, lines: [$line]}]
      elif .open then .entries[-1].lines += [$line]
      else . end) | .entries)[]
    | .text = (.lines[1:] | map(sub("^      "; "")) | join("\n"))
    | . as $entry
    | select($allowed[0] | any(allows($entry)) | not)
    | "\($service): \(.lines | join("\n"))"' "$work/$service") \
    || unread "the log of $service could not be judged"
  [ -z "$errors" ] || { printf '%s\n' "$errors"; found=1; }
done

if [ "$found" -eq 1 ]; then
  echo "stack-errors: the $run run logged the errors above; fix them, or allow one that the run itself causes in scripts/stack-errors.json" >&2
fi
exit "$found"
