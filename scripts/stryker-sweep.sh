#!/usr/bin/env bash
# Usage: scripts/stryker-sweep.sh --project <Name>.csproj [stryker args...]
#        scripts/stryker-sweep.sh --subject-of <path>
#
# Restores the solution of the repository the current directory is in, then
# runs `dotnet stryker` from src/<Name> against only that project's own unit
# test project, src/<Name>.Tests.Unit (ADR 0010), with src/stryker-config.json
# and the solution passed explicitly. Paths in the arguments are relative to
# src/.
#
# --subject-of prints <Name> when <path>, relative to src/, is in
# <Name>.Tests.Unit, and nothing otherwise.
#
# Exit: Stryker's own status, or 1 when --project is missing, the project has
# no unit test project, the restore fails, or Stryker logged that it could not
# analyse a project (it then leaves that project unmutated and still reports a
# score).
set -uo pipefail

suffix=.Tests.Unit

if [ "${1:-}" = --subject-of ]; then
  path="${2:?--subject-of needs a path}"
  case "$path" in
    *"$suffix"/*) echo "${path%%"$suffix"/*}" ;;
  esac
  exit 0
fi

root=$(git rev-parse --show-toplevel) || exit 1
cd "$root/src" || exit 1

args=("$@")
project=''
for ((i = 0; i < ${#args[@]}; i++)); do
  if [ "${args[i]}" = --project ] && [ $((i + 1)) -lt ${#args[@]} ]; then
    project="${args[i + 1]%.csproj}"
  fi
done

if [ -z "$project" ]; then
  echo '::error::stryker-sweep.sh needs --project <Name>.csproj: every run is one project against its own tests'
  exit 1
fi
tests="$project$suffix/$project$suffix.csproj"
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

dotnet restore Anichron.slnx || exit 1

log=$(mktemp "${TMPDIR:-/tmp}/stryker-sweep.XXXXXXXX")
trap 'rm -f "$log"' EXIT

(cd "$project" && dotnet stryker "${args[@]}") 2>&1 | tee "$log"
status=${PIPESTATUS[0]}

if dropped=$(grep -oE 'Analysis of project [^ ]+ failed' "$log"); then
  while IFS= read -r line; do
    echo "::error::Stryker left a project unmutated: $line"
  done <<<"$dropped"
  exit 1
fi
exit "$status"
