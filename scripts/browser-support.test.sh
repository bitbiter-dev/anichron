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

# A fake pnpm: `exec browserslist` in the package's folder prints $work/resolved, one
# "<browser> <version>" per line; with $work/pnpm-fails present it fails. Every call is logged.
mkdir -p "$work/bin"
cat > "$work/bin/pnpm" <<FAKE
#!/usr/bin/env bash
echo "\$*" >> "$work/pnpm-calls"
[ -f "$work/pnpm-fails" ] && { echo 'pnpm broke' >&2; exit 1; }
[ "\$*" = "--dir $work exec browserslist" ] || { echo "unexpected: \$*" >&2; exit 1; }
cat "$work/resolved"
FAKE
chmod +x "$work/bin/pnpm"

resolved() { printf '%s\n' "$@" > "$work/resolved"; }

# run <args...>: sets out and status.
run() {
  rm -f "$work/pnpm-calls"
  out=$(PATH="$work/bin:$PATH" "$script" "$@" "$work/package.json" "$work/README.md" 2>&1); status=$?
}

logo='https://raw.githubusercontent.com/alrra/browser-logos/58881b84c4d73adc03c06fa2c275a7abee02d935/src'
row() { printf '| <img src="%s/%s" alt="" width="24" height="24"> | %s | %s |' "$logo" "$1" "$2" "$3"; }

floors=('ios_saf 18.2' 'ios_saf 17.5' 'ios_saf 17.6' 'safari 17.5' 'safari 26.0' 'chrome 126' 'chrome 125'
  'and_chr 159' 'edge 125' 'firefox 127' 'firefox 140' 'and_ff 162')

echo "writing the table"

package 'baseline widely available'
readme
resolved "${floors[@]}"
run
assert_eq "it succeeds" '0' "$status"
assert_eq "a row per Baseline core browser with its oldest version; Android takes its desktop engine's" \
"# App

Intro.

<!-- browser-support:start -->
| | Browser | Oldest supported |
|---|---|---|
$(row safari-ios/safari-ios_48x48.png 'Safari on iOS' 17.5)
$(row safari/safari_48x48.png Safari 17.5)
$(row chrome/chrome_48x48.png Chrome 125)
$(row chrome/chrome_48x48.png 'Chrome for Android' 125)
$(row edge/edge_48x48.png Edge 125)
$(row firefox/firefox_48x48.png Firefox 127)
$(row firefox/firefox_48x48.png 'Firefox for Android' 127)
<!-- browser-support:end -->

## After" "$(cat "$work/README.md")"

resolved 'ios_saf 9.3' 'ios_saf 10.0' 'safari 17.5' 'chrome 125' 'edge 125' 'firefox 127'
readme
run
assert_contains "versions compare as numbers, not text" "| Safari on iOS | 9.3 |" "$(cat "$work/README.md")"

package 'Baseline Widely Available'
readme
resolved "${floors[@]}"
run
assert_eq "the query is read regardless of case" '0' "$status"

resolved 'ios_saf 17.5' 'safari 17.5' 'chrome 125' 'firefox 127'
readme
run
assert_eq "a core browser the query does not resolve fails" '1' "$status"
assert_contains "and names it" "edge" "$out"
assert_eq "and leaves the file alone" "stale" "$(sed -n 6p "$work/README.md")"

touch "$work/pnpm-fails"
run
assert_eq "a failing browserslist fails" '1' "$status"
assert_contains "and shows why" 'pnpm broke' "$out"
rm "$work/pnpm-fails"

echo "--check"

package 'baseline widely available'
readme
resolved "${floors[@]}"
run
touch "$work/pnpm-fails"
run --check
assert_eq "--check passes on a current table" '0' "$status"
assert_contains "and says so" 'is current' "$out"
assert_eq "without resolving the query" 'no' "$([ -f "$work/pnpm-calls" ] && echo yes || echo no)"

sed -i.bak 's/| Edge | 125 |/| Edge | 124 |/' "$work/README.md"
run --check
assert_eq "--check passes when only a floor moved, so a caniuse-lite bump never fails CI" '0' "$status"

before=$(cat "$work/README.md")
sed -i.bak 's/| Edge |/| Edge (old) |/' "$work/README.md"
run --check
assert_eq "--check fails when the browsers differ" '1' "$status"
assert_contains "names the file" 'README.md is stale' "$out"
assert_contains "shows the drift" '+| <img' "$out"
assert_contains "and says how to fix it" 'Run scripts/browser-support.sh' "$out"
assert_eq "and leaves the file alone" "$(sed 's/| Edge |/| Edge (old) |/' <<<"$before")" "$(cat "$work/README.md")"
rm "$work/pnpm-fails"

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
