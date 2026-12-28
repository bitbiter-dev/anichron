#!/usr/bin/env bash
# Usage: scripts/browser-support.sh [--check] [<package.json> <README.md>]
#
# Writes the README's browser support table from the UI's browserslist field
# (src/Anichron.UI/package.json, ADR 0027): for "baseline widely available",
# one row per Baseline core browser with its logo (alrra/browser-logos, pinned
# below), its name and the oldest version the query resolves to (the package's
# `browser-floor` script, which the floor run's Chrome also comes from). caniuse-lite lists only the newest Android
# release, so Chrome and Firefox for Android take their desktop engine's
# version. Firefox for iOS gets a row beside them: its current version, on iOS
# Safari's oldest, since iOS supplies its engine. The table replaces the lines
# between <!-- browser-support:start --> and <!-- browser-support:end -->. Any
# other query fails.
# The query moves with the date, so Renovate rewrites the table after each UI
# dependency update (renovate.json5).
#   --check   writes nothing and fails if the table's browsers differ. It
#             ignores the versions, so neither a caniuse-lite bump nor the date
#             fails it, and needs no Node. The Docs job runs it.
#
# Exit: 0 written or current; 1 stale, an unknown query, an unresolved browser or no markers; 2 usage.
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

# name|logo|browserslist id whose oldest version the row shows|optional wording around the version, at %s
browsers=(
  'Safari on iOS|safari-ios/safari-ios_48x48.png|ios_saf'
  'Safari|safari/safari_48x48.png|safari'
  'Chrome|chrome/chrome_48x48.png|chrome'
  'Chrome for Android|chrome/chrome_48x48.png|chrome'
  'Edge|edge/edge_48x48.png|edge'
  'Firefox|firefox/firefox_48x48.png|firefox'
  'Firefox for Android|firefox/firefox_48x48.png|firefox'
  'Firefox for iOS|firefox/firefox_48x48.png|ios_saf|Current version, on iOS %s or later'
)

# oldest <id> < resolved: the browser's oldest version, or nothing.
oldest() {
  awk -v id="$1" '$1 == id { print $2 }'
}

# table <resolved file or empty>: with no file, every version is "…", for --check.
table() {
  local query browser name logo id wording version
  echo '| | Browser | Oldest supported |'
  echo '|---|---|---|'
  while IFS= read -r query; do
    [ "${query,,}" = 'baseline widely available' ] \
      || die "'$query' is not 'baseline widely available': teach scripts/browser-support.sh to put it in words"
    for browser in "${browsers[@]}"; do
      IFS='|' read -r name logo id wording <<<"$browser"
      version='…'
      if [ -n "$1" ]; then
        version="$(oldest "$id" < "$1")"
        [ -n "$version" ] || die "the query resolves to no version of $id"
        [ -z "$wording" ] || version="${wording/'%s'/$version}"
      fi
      printf '| <img src="%s/%s" alt="" width="24" height="24"> | %s | %s |\n' "$logos" "$logo" "$name" "$version"
    done
  done < <(jq -r '.browserslist[]' "$package")
}

grep -qxF "$start" "$readme" && grep -qxF "$end" "$readme" \
  || die "$readme has no '$start' and '$end' lines"

# written <rows>: the README with the rows between the markers.
written() {
  START="$start" END_="$end" ROWS="$1" awk '
    $0 == ENVIRON["START"] { print; print ENVIRON["ROWS"]; skip = 1; next }
    $0 == ENVIRON["END_"] { skip = 0 }
    !skip { print }' "$readme"
}

if $check; then
  rows="$(table '')"
  current="$(sed -E '/^\| <img /s/\| [^|]* \|$/| … |/' "$readme")"
  if ! drift=$(diff -u --label "$readme" --label 'from browserslist' <(printf '%s\n' "$current") <(written "$rows")); then
    printf '%s is stale.\n\n%s\n\nRun scripts/browser-support.sh and commit the result.\n' "$readme" "$drift" >&2
    exit 1
  fi
  printf '%s is current.\n' "$readme"
  exit 0
fi

resolved="$(mktemp)"
trap 'rm -f "$resolved"' EXIT
pnpm --dir "$(dirname "$package")" --silent browser-floor > "$resolved" || die 'browser-floor failed'
rows="$(table "$resolved")"
written "$rows" > "$readme.new"
mv "$readme.new" "$readme"
printf 'browser-support: wrote the table in %s\n' "$readme"
