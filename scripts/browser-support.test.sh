#!/usr/bin/env bash
# Tests for browser-support.sh. Run: scripts/browser-support.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
script="$here/browser-support.sh"
failures=0
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }

assert_eq() {
  if [ "$2" = "$3" ]; then pass "$1"; else fail "$1" "$2" "$3"; fi
}

assert_contains() {
  case "$3" in
    *"$2"*) pass "$1" ;;
    *) fail "$1" "output containing '$2'" "$3" ;;
  esac
}

# package <query>...: a package.json whose browserslist holds the queries.
package() {
  printf '%s\n' "$@" | jq -R . | jq -s '{name: "ui", browserslist: .}' > "$work/package.json"
}

readme() {
  cat > "$work/README.md" <<'EOF'
# App

Intro.

<!-- browser-support:start -->
stale
<!-- browser-support:end -->

## After
EOF
}

# run <args...>: sets out and status.
run() {
  out=$("$script" "$@" "$work/package.json" "$work/README.md" 2>&1); status=$?
}

logo='https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src'

echo "writing the table"

package 'last 2 iOS major versions' 'last 3 Firefox versions'
readme
run
assert_eq "it succeeds" '0' "$status"
assert_eq "each query becomes a row with its logo, name and words, between the markers" \
"# App

Intro.

<!-- browser-support:start -->
| | Browser | Supported |
|---|---|---|
| <img src=\"$logo/safari-ios/safari-ios_48x48.png\" alt=\"\" width=\"24\" height=\"24\"> | Safari on iOS | last 2 major versions |
| <img src=\"$logo/firefox/firefox_48x48.png\" alt=\"\" width=\"24\" height=\"24\"> | Firefox | last 3 versions |
<!-- browser-support:end -->

## After" "$(cat "$work/README.md")"

package 'last 2 Safari major versions' 'last 2 Chrome versions' 'last 2 ChromeAndroid versions' 'last 1 Edge version'
readme
run
table=$(cat "$work/README.md")
assert_contains "Safari has its own logo" "$logo/safari/safari_48x48.png\" alt=\"\" width=\"24\" height=\"24\"> | Safari | last 2 major versions |" "$table"
assert_contains "Chrome has its own logo" "$logo/chrome/chrome_48x48.png\" alt=\"\" width=\"24\" height=\"24\"> | Chrome | last 2 versions |" "$table"
assert_contains "Chrome for Android shows Chrome's logo" "$logo/chrome/chrome_48x48.png\" alt=\"\" width=\"24\" height=\"24\"> | Chrome for Android | last 2 versions |" "$table"
assert_contains "one version reads in the singular" "| Edge | last version |" "$table"

package 'last 2 ios_saf versions' 'last 2 and_chr versions' 'last 2 ff versions'
readme
run
table=$(cat "$work/README.md")
assert_contains "browserslist's short names are known" "| Safari on iOS | last 2 versions |" "$table"
assert_contains "and_chr is Chrome for Android" "| Chrome for Android | last 2 versions |" "$table"
assert_contains "ff is Firefox" "| Firefox | last 2 versions |" "$table"

echo "--check"

package 'last 2 Chrome versions'
readme
run
run --check
assert_eq "--check passes on a current table" '0' "$status"
assert_contains "and says so" 'is current' "$out"

before=$(cat "$work/README.md")
package 'last 3 Chrome versions'
run --check
assert_eq "--check fails on a stale table" '1' "$status"
assert_contains "names the file" 'README.md is stale' "$out"
assert_contains "shows the drift" '+| <img' "$out"
assert_contains "and says how to fix it" 'Run scripts/browser-support.sh' "$out"
assert_eq "and leaves the file alone" "$before" "$(cat "$work/README.md")"

echo "failures"

package 'last 2 Opera versions'
readme
run
assert_eq "an unknown browser fails" '1' "$status"
assert_contains "and names it" "unknown browser 'Opera'" "$out"
assert_eq "and leaves the file alone" "stale" "$(sed -n 6p "$work/README.md")"

package '> 0.5%'
run
assert_eq "a query of another shape fails" '1' "$status"
assert_contains "and quotes it" "'> 0.5%'" "$out"

package 'last 2 Chrome versions'
printf '# App\n' > "$work/README.md"
run
assert_eq "a README without the markers fails" '1' "$status"
assert_contains "and names the markers" 'browser-support:start' "$out"

out=$("$script" --bogus 2>&1); status=$?
assert_eq "an unknown option is a usage error" '2' "$status"

if [ "$failures" -gt 0 ]; then
  printf '\n%d failure(s)\n' "$failures"
  exit 1
fi
printf '\nall passed\n'
