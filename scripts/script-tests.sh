#!/usr/bin/env bash
# Usage: scripts/script-tests.sh [--ui] [dir]
#
# Runs the helper-script tests, the *.test.sh files in <dir> (default:
# scripts/): with --ui those of the UI's scripts (ui-*.test.sh, which need the
# UI's pnpm), otherwise the rest. Files run side by side, SCRIPT_TESTS_JOBS at
# a time (default: the CPU count). A file with the header line
# `# script-tests: serial` (it builds src or writes tracked files) runs alone,
# after the others. Each file's output is printed whole once it finishes, then
# the failed files are named.
#
# Exit 0: every file passed. Exit 1: a file failed. Exit 2: usage, or no tests.
set -uo pipefail

ui=false
dir=''
while [ "$#" -gt 0 ]; do
  case "$1" in
    --ui) ui=true; shift ;;
    -h|--help) sed -n '2,12p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    -*) echo "unknown option: $1" >&2; exit 2 ;;
    *) dir="$1"; shift ;;
  esac
done
dir="${dir:-$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)}"
jobs="${SCRIPT_TESTS_JOBS:-$(getconf _NPROCESSORS_ONLN)}"

parallel=()
serial=()
for file in "$dir"/*.test.sh; do
  [ -f "$file" ] || continue
  case "$(basename "$file")" in
    ui-*) $ui || continue ;;
    *) ! $ui || continue ;;
  esac
  if grep -qx '# script-tests: serial' "$file"; then serial+=("$file"); else parallel+=("$file"); fi
done
total=$((${#parallel[@]} + ${#serial[@]}))
[ "$total" -gt 0 ] || { echo "no tests to run in $dir" >&2; exit 2; }

logs=$(mktemp -d "${TMPDIR:-/tmp}/script-tests.XXXXXXXX") \
  || { echo 'could not create a temp dir' >&2; exit 2; }
declare -A names=() started=()
failed=()

# Job control starts each file in a process group of its own, with Ctrl-C
# handled as when it runs alone; stopping the runner stops those groups.
set -m
stop() {
  local pid
  for pid in "${!names[@]}"; do kill -TERM -- "-$pid" 2>/dev/null; done
  rm -rf "$logs"
}
trap stop EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

start() {
  local name
  name=$(basename "$1")
  "$1" >"$logs/$name.log" 2>&1 &
  names[$!]="$name"
  started[$!]=$SECONDS
}

finish_one() {
  local pid status name
  wait -n -p pid
  status=$?
  name="${names[$pid]}"
  cat "$logs/$name.log"
  if [ "$status" -eq 0 ]; then
    printf '== %s passed in %ss\n\n' "$name" $((SECONDS - started[$pid]))
  else
    printf '== %s FAILED (exit %s) in %ss\n\n' "$name" "$status" $((SECONDS - started[$pid]))
    failed+=("$name (exit $status)")
  fi
  unset 'names[$pid]' 'started[$pid]'
}

for file in "${parallel[@]}"; do
  [ "${#names[@]}" -lt "$jobs" ] || finish_one
  start "$file"
done
while [ "${#names[@]}" -gt 0 ]; do finish_one; done
for file in "${serial[@]}"; do
  start "$file"
  finish_one
done

if [ "${#failed[@]}" -gt 0 ]; then
  echo "${#failed[@]} of $total script test files failed:"
  printf '  %s\n' "${failed[@]}"
  exit 1
fi
echo "all $total script test files passed"
