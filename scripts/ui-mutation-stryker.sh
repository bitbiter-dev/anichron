#!/usr/bin/env bash
# Usage: scripts/ui-mutation-stryker.sh changed|shard [<argument>...]
#
# The UI mutation runs' one call of StrykerJS, between two of the tool
# (scripts/tools.sh ui-mutation): `<command> <argument>...` seeds, checks and
# prints the Stryker arguments after a `run` line (nothing to run prints
# nothing; --print prints the arguments alone, passed through). StrykerJS then
# runs with them in src/Anichron.UI under the heavy lock (scripts/with-lock.sh),
# after clearing sandboxes an aborted run left behind (its static-leaks
# reporter exits mid-run); `<command>-ran <status> <argument>...` records what
# it measured and gives the exit code. Callers: ui-mutation-changed.sh and
# ui-mutation-shard.sh, whose headers say what each run does. It passes
# StrykerJS no flag of its own.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
command="$1"
shift
tools=$("$here/tools.sh" --build)
planned=$(dotnet "$tools" ui-mutation "$command" "$@")
[ -n "$planned" ] || exit 0
if [ "$(head -n 1 <<<"$planned")" != run ]; then
  printf '%s\n' "$planned"
  exit 0
fi
mapfile -t arguments < <(sed 1d <<<"$planned")

ui="$here/../src/Anichron.UI"
status=0
(
  cd "$ui"
  "$here/with-lock.sh" heavy sh -c 'rm -rf "$1" && shift && exec "$@"' sh \
    "$(jq -r '.tempDirName // ".stryker-tmp"' stryker.config.json)" \
    pnpm exec stryker run "${arguments[@]+"${arguments[@]}"}"
) || status=$?
exec dotnet "$tools" ui-mutation "$command-ran" "$status" "$@"
