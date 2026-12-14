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

package 'baseline widely available'
readme
run
assert_eq "it succeeds" '0' "$status"
assert_eq "Baseline Widely available becomes a row per core browser, with its logo and the window in words" \
"# App

Intro.

<!-- browser-support:start -->
| | Browser | Supported |
|---|---|---|
| <img src=\"$logo/safari-ios/safari-ios_48x48.png\" alt=\"\" width=\"24\" height=\"24\"> | Safari on iOS | ✅ last 2½ years |
| <img src=\"$logo/safari/safari_48x48.png\" alt=\"\" width=\"24\" height=\"24\"> | Safari | ✅ last 2½ years |
| <img src=\"$logo/chrome/chrome_48x48.png\" alt=\"\" width=\"24\" height=\"24\"> | Chrome | ✅ last 2½ years |
| <img src=\"$logo/chrome/chrome_48x48.png\" alt=\"\" width=\"24\" height=\"24\"> | Chrome for Android | ✅ last 2½ years |
| <img src=\"$logo/edge/edge_48x48.png\" alt=\"\" width=\"24\" height=\"24\"> | Edge | ✅ last 2½ years |
| <img src=\"$logo/firefox/firefox_48x48.png\" alt=\"\" width=\"24\" height=\"24\"> | Firefox | ✅ last 2½ years |
| <img src=\"$logo/firefox/firefox_48x48.png\" alt=\"\" width=\"24\" height=\"24\"> | Firefox for Android | ✅ last 2½ years |
<!-- browser-support:end -->

## After" "$(cat "$work/README.md")"

package 'Baseline Widely Available'
readme
run
assert_eq "the query is read regardless of case" '0' "$status"

echo "--check"

package 'baseline widely available'
readme
run
run --check
assert_eq "--check passes on a current table" '0' "$status"
assert_contains "and says so" 'is current' "$out"

before=$(cat "$work/README.md")
sed -i.bak 's/| Edge |/| Edge (old) |/' "$work/README.md"
run --check
assert_eq "--check fails on a stale table" '1' "$status"
assert_contains "names the file" 'README.md is stale' "$out"
assert_contains "shows the drift" '+| <img' "$out"
assert_contains "and says how to fix it" 'Run scripts/browser-support.sh' "$out"
assert_eq "and leaves the file alone" "$(sed 's/| Edge |/| Edge (old) |/' <<<"$before")" "$(cat "$work/README.md")"

echo "failures"

package 'last 2 Opera versions'
readme
run
assert_eq "another query fails" '1' "$status"
assert_contains "and quotes it" "'last 2 Opera versions'" "$out"
assert_eq "and leaves the file alone" "stale" "$(sed -n 6p "$work/README.md")"

package 'baseline 2024'
run
assert_eq "another Baseline set fails" '1' "$status"

package 'baseline widely available'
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
