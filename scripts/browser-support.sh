#!/usr/bin/env bash
# Usage: scripts/browser-support.sh [--check] [<package.json> <README.md>]
#
# Writes the README's browser support table from the UI's browserslist field
# (src/Anichron.UI/package.json, ADR 0027): for "baseline widely available",
# one row per Baseline core browser with its logo (alrra/browser-logos, pinned
# below), its name and the window in words. Widely available reaches back 30
# months (baseline-browser-mapping). It replaces the lines between
# <!-- browser-support:start --> and <!-- browser-support:end -->. Any other
# query fails.
#   --check   writes nothing and fails if the table differs. The Docs job runs it.
#
# Exit: 0 written or current; 1 stale, an unknown query or no markers; 2 usage.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
logos='https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src'
start='<!-- browser-support:start -->'
end='<!-- browser-support:end -->'

usage() { echo 'usage: scripts/browser-support.sh [--check] [<package.json> <README.md>]' >&2; exit 2; }
die() { printf 'browser-support: %s\n' "$*" >&2; exit 1; }

check=false
if [ "${1:-}" = --check ]; then check=true; shift; fi
case "${1:-}" in -*) usage ;; esac
case "$#" in
  0) package="$root/src/Anichron.UI/package.json"; readme="$root/README.md" ;;
  2) package="$1"; readme="$2" ;;
  *) usage ;;
esac

core=(
  'Safari on iOS|safari-ios/safari-ios_48x48.png'
  'Safari|safari/safari_48x48.png'
  'Chrome|chrome/chrome_48x48.png'
  'Chrome for Android|chrome/chrome_48x48.png'
  'Edge|edge/edge_48x48.png'
  'Firefox|firefox/firefox_48x48.png'
  'Firefox for Android|firefox/firefox_48x48.png'
)

table() {
  local query browser
  echo '| | Browser | Supported |'
  echo '|---|---|---|'
  while IFS= read -r query; do
    [ "${query,,}" = 'baseline widely available' ] \
      || die "'$query' is not 'baseline widely available': teach scripts/browser-support.sh to put it in words"
    for browser in "${core[@]}"; do
      printf '| <img src="%s/%s" alt="" width="24" height="24"> | %s | ✅ last 2½ years |\n' "$logos" "${browser#*|}" "${browser%%|*}"
    done
  done < <(jq -r '.browserslist[]' "$package")
}

grep -qxF "$start" "$readme" && grep -qxF "$end" "$readme" \
  || die "$readme has no '$start' and '$end' lines"

rows="$(table)"
written="$(START="$start" END_="$end" ROWS="$rows" awk '
  $0 == ENVIRON["START"] { print; print ENVIRON["ROWS"]; skip = 1; next }
  $0 == ENVIRON["END_"] { skip = 0 }
  !skip { print }' "$readme")"

if $check; then
  if ! drift=$(diff -u --label "$readme" --label 'from browserslist' "$readme" <(printf '%s\n' "$written")); then
    printf '%s is stale.\n\n%s\n\nRun scripts/browser-support.sh and commit the result.\n' "$readme" "$drift" >&2
    exit 1
  fi
  printf '%s is current.\n' "$readme"
  exit 0
fi

printf '%s\n' "$written" > "$readme"
printf 'browser-support: wrote the table in %s\n' "$readme"
