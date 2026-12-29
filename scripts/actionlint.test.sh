#!/usr/bin/env bash
# Tests for actionlint.sh with a stand-in for actionlint.
# Run: scripts/actionlint.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"

work=$(mktemp -d "${TMPDIR:-/tmp}/actionlint-test.XXXXXXXX") \
  || { echo 'could not create a temp dir' >&2; exit 1; }
trap 'rm -rf "$work"' EXIT

mkdir -p "$work/bin" "$work/repo/scripts" "$work/repo/.github/workflows" "$work/repo/.github/actions/lfs"
cp "$here/actionlint.sh" "$work/repo/scripts/"
sha=0123456789abcdef0123456789abcdef01234567
printf '      - uses: actions/checkout@%s # v6.1.0\n      - uses: ./.github/actions/lfs\n' "$sha" >"$work/repo/.github/workflows/ci.yml"
printf 'name: lfs\n' >"$work/repo/.github/actions/lfs/action.yml"
printf 'self-hosted-runner: {}\n' >"$work/repo/.github/actionlint.yaml"
before=$(cat "$work/repo/.github/workflows/ci.yml")
cat >"$work/bin/actionlint" <<'EOF'
#!/usr/bin/env bash
echo "arguments: $*"
echo "shellcheck: $SHELLCHECK_OPTS"
[ -d .git ] && find .github -type f | sort
cat .github/workflows/ci.yml
exit 3
EOF
chmod +x "$work/bin/actionlint"
export PATH="$work/bin:$PATH" TMPDIR="$work/tmp"
mkdir "$TMPDIR"

echo "the linted copy"

cd / || exit 1
out=$("$work/repo/scripts/actionlint.sh" .github/workflows/ci.yml 2>&1); status=$?
assert_eq "its exit code is actionlint's" 3 "$status"
assert_contains 'a named workflow is passed on' 'arguments: .github/workflows/ci.yml' "$out"
assert_contains "the scripts' severity holds" 'shellcheck: --severity=warning' "$out"
assert_contains 'a pinned action is read as its major tag' 'uses: actions/checkout@v6' "$out"
assert_lacks 'no pin is left' "$sha" "$out"
assert_contains 'the local actions and the settings are there, and nothing else' \
  $'.github/actionlint.yaml\n.github/actions/lfs/action.yml\n.github/workflows/ci.yml\n      -' "$out"

echo "what it leaves"

assert_eq 'the checkout is unchanged' "$before" "$(cat "$work/repo/.github/workflows/ci.yml")"
assert_eq 'the copy is gone' '' "$(ls -A "$TMPDIR")"

finish_tests
