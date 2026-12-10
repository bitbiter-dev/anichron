#!/usr/bin/env bash
# Usage: scripts/stryker-callers.sh <ERE> [repo-root]
#        scripts/stryker-callers.sh --list [repo-root]
#
# The lines a mutation guard reads for the flags its tool is passed. A caller
# is a workflow, the hook config, a helper script or the UI's package.json;
# the guards, their tests and scripts/fixtures are not. --list prints every
# caller's path. A unit is a workflow step, or a whole other caller. Printed
# as `<path><TAB><line>`: every line but a comment or a blank of each unit
# that names the tool (one such line matches <ERE>), and in any other unit
# each such line naming stryker.
#
# Exit 0: printed, possibly nothing. Exit 2: usage.
set -euo pipefail

if [ "$#" -lt 1 ] || [ -z "$1" ]; then
  echo "usage: scripts/stryker-callers.sh <ERE>|--list [repo-root]" >&2
  exit 2
fi
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
root="${2:-$(cd "$here/.." && pwd)}"

callers=()
while IFS= read -r file; do
  callers+=("$file")
done < <(cd "$root" && {
  find .github/workflows scripts .husky -type f \
    \( -name '*.yml' -o -name '*.yaml' -o -name '*.sh' -o -name '*.json' \) \
    ! -name '*.test.sh' ! -path 'scripts/fixtures/*' ! -path scripts/mutation-guard.sh \
    ! -path scripts/ui-mutation-guard.sh ! -path scripts/stryker-callers.sh 2>/dev/null || true
  [ ! -f src/Anichron.UI/package.json ] || echo src/Anichron.UI/package.json
} | sort)

[ "${#callers[@]}" -gt 0 ] || exit 0
if [ "$1" = --list ]; then
  printf '%s\n' "${callers[@]}"
  exit 0
fi

cd "$root"
TOOL_ERE="$1" awk '
  function flush(  i) {
    for (i = 1; i <= count; i++) if (named || unit[i] ~ /stryker/) print file "\t" unit[i]
    count = 0; named = 0
  }
  function start(indent, dash) { flush(); unit_indent = indent; unit_dash = dash }
  FNR == 1 { flush(); file = FILENAME; workflow = file ~ /\.ya?ml$/; unit_indent = -1; unit_dash = 0; in_block = 0 }
  /^[[:space:]]*(#|$)/ { next }
  {
    if (workflow) {
      match($0, /^ */); indent = RLENGTH
      if (!in_block || indent <= block_indent) {
        in_block = 0
        dash = $0 ~ /^ *- /
        if (indent <= unit_indent || (dash && !unit_dash)) start(indent, dash)
        if ($0 ~ /:[[:space:]]*[|>][-+0-9]*[[:space:]]*$/) { in_block = 1; block_indent = indent }
      }
    }
    unit[++count] = $0
    if ($0 ~ ENVIRON["TOOL_ERE"]) named = 1
  }
  END { flush() }
' "${callers[@]}"
