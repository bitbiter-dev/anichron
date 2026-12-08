#!/usr/bin/env bash
# Usage: scripts/stryker-sweep.sh [stryker args...]
#
# Restores the solution, then runs `dotnet stryker` with the given arguments
# (paths in them are relative to src/).
#
# With `--project <Name>.csproj`, Stryker runs from src/<Name> against only
# that project's own unit test project, src/<Name>.Tests.Unit (ADR 0010), with
# src/stryker-config.json and the solution passed explicitly. Without it,
# Stryker runs from src/ in solution mode.
#
# Exit: Stryker's own status, or 1 when the restore fails, the project has no
# unit test project, or Stryker logged that it could not analyse a project (it
# then leaves that project unmutated and still reports a score).
set -uo pipefail

root=$(git rev-parse --show-toplevel) || exit 1
cd "$root/src" || exit 1

args=("$@")
project=''
for ((i = 0; i < ${#args[@]}; i++)); do
  if [ "${args[i]}" = --project ] && [ $((i + 1)) -lt ${#args[@]} ]; then
    project="${args[i + 1]%.csproj}"
  fi
done

dir='.'
if [ -n "$project" ]; then
  tests="$project.Tests.Unit/$project.Tests.Unit.csproj"
  if [ ! -f "$tests" ]; then
    echo "::error::$project has no unit test project ($tests)"
    exit 1
  fi
  for ((i = 0; i < ${#args[@]}; i++)); do
    if [ "${args[i]}" = --output ] && [ $((i + 1)) -lt ${#args[@]} ] && [[ "${args[i + 1]}" != /* ]]; then
      args[i + 1]="../${args[i + 1]}"
    fi
  done
  args+=(--config-file ../stryker-config.json --solution ../Anichron.slnx --test-project "../$tests")
  dir="$project"
fi

dotnet restore Anichron.slnx || exit 1

log=$(mktemp "${TMPDIR:-/tmp}/stryker-sweep.XXXXXXXX")
trap 'rm -f "$log"' EXIT

(cd "$dir" && dotnet stryker "${args[@]}") 2>&1 | tee "$log"
status=${PIPESTATUS[0]}

if dropped=$(grep -oE 'Analysis of project [^ ]+ failed' "$log"); then
  while IFS= read -r line; do
    echo "::error::Stryker left a project unmutated: $line"
  done <<<"$dropped"
  exit 1
fi
exit "$status"
