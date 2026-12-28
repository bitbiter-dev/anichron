#!/usr/bin/env bash
# Usage: scripts/stryker-callers.sh <ERE> [repo-root]
#        scripts/stryker-callers.sh --list [repo-root]
#
# The lines a mutation guard reads for the flags its tool is passed. A caller
# is a workflow, the hook config, a helper script or the UI's package.json;
# the guards, their tests, scripts/fixtures and scripts/verification.json, which
# lists the calls agents may not make, are not. --list prints every caller's path. A unit is a whole caller, but in a workflow, read with yq and
# printed back as block-style YAML without its comments, each step, each job
# without its steps, and the rest of the file are units. Printed as
# `<path><TAB><line>`: every line but a comment or a blank of each unit that
# names the tool (one such line matches <ERE>), and in any other unit each such
# line naming stryker.
#
# Exit 0: printed, possibly nothing. Exit 1: a workflow yq cannot read.
# Exit 2: usage.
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
    ! -path scripts/ui-mutation-guard.sh ! -path scripts/stryker-callers.sh \
    ! -path scripts/verification.json 2>/dev/null || true
  [ ! -f src/Anichron.UI/package.json ] || echo src/Anichron.UI/package.json
} | sort)

[ "${#callers[@]}" -gt 0 ] || exit 0
if [ "$1" = --list ]; then
  printf '%s\n' "${callers[@]}"
  exit 0
fi

# A workflow's units, each a YAML document; any other caller as it is.
units() {
  case "$1" in
    *.yml|*.yaml)
      yq -o=json "$1" \
        | jq '[del(.jobs)] + [.jobs // {} | .[] | del(.steps), (.steps // [])[]]' \
        | yq -P '.[] | split_doc' ;;
    *) cat "$1" ;;
  esac
}

cd "$root"
for file in "${callers[@]}"; do
  units "$file" | TOOL_ERE="$1" awk -v file="$file" -v workflow="$([[ "$file" =~ \.ya?ml$ ]] && echo 1 || echo 0)" '
    function flush(  i) {
      for (i = 1; i <= count; i++) if (named || unit[i] ~ /stryker/) print file "\t" unit[i]
      count = 0; named = 0
    }
    workflow && /^---$/ { flush(); next }
    /^[[:space:]]*(#|$)/ { next }
    { unit[++count] = $0; if ($0 ~ ENVIRON["TOOL_ERE"]) named = 1 }
    END { flush() }
  '
done
