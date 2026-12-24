#!/usr/bin/env bash
# Usage: scripts/stryker-sweep.sh --project <Name>.csproj [stryker args...]
#
# Restores the solution of the repository the current directory is in, then
# runs `dotnet stryker` from src/<Name> against only that project's own unit
# test project, src/<Name>.Tests.Unit (ADR 0010), with src/stryker-config.json
# and the solution passed explicitly. Paths in the arguments are relative to
# src/.
#
# The dots reporter's line, a character per tested mutant, is shown as a count
# at most every STRYKER_PROGRESS_SECONDS (default 30) and once at its end.
#
# Exit: Stryker's own status, or 1 when --project is missing, the project has
# no unit test project, the restore fails, or Stryker logged that it could not
# analyse a project (it then leaves that project unmutated and still reports a
# score).
set -uo pipefail

suffix=.Tests.Unit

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

# show_dots <total>: reads the dots up to the blank line after them. A log line
# among them is shown as it is; an errored mutant has no dot.
show_dots() {
  local total=$1 tested=0 survived=0 timed_out=0 shown=$SECONDS line_start=false char rest
  say_count() { echo "mutation progress: $tested of $total tested, $survived survived, $timed_out timed out"; }
  while IFS= read -r -n 1 char; do
    case "$char" in
      '')
        if $line_start; then break; fi
        line_start=true
        continue ;;
      $'\e') IFS= read -r -dm rest; continue ;;
      .) ;;
      S) survived=$((survived + 1)) ;;
      T) timed_out=$((timed_out + 1)) ;;
      *)
        IFS= read -r rest
        printf '%s\n' "$char$rest"
        line_start=true
        continue ;;
    esac
    line_start=false
    tested=$((tested + 1))
    if [ "$tested" -lt "$total" ] && [ $((SECONDS - shown)) -ge "${STRYKER_PROGRESS_SECONDS:-30}" ]; then
      say_count
      shown=$SECONDS
    fi
  done
  say_count
}

show_output() {
  local line
  while IFS= read -r line || [ -n "$line" ]; do
    printf '%s\n' "$line"
    if [[ "$line" =~ ([0-9]+)\ +total\ mutants\ will\ be\ tested ]]; then
      show_dots "${BASH_REMATCH[1]}"
    fi
  done
}

dotnet restore Anichron.slnx || exit 1

log=$(mktemp "${TMPDIR:-/tmp}/stryker-sweep.XXXXXXXX")
trap 'rm -f "$log"' EXIT

(cd "$project" && dotnet stryker "${args[@]}") 2>&1 | tee "$log" | show_output
status=${PIPESTATUS[0]}

if dropped=$(grep -oE 'Analysis of project [^ ]+ failed' "$log"); then
  while IFS= read -r line; do
    echo "::error::Stryker left a project unmutated: $line"
  done <<<"$dropped"
  exit 1
fi
exit "$status"
