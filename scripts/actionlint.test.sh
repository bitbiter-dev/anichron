#!/usr/bin/env bash
# Tests for actionlint.sh with a stand-in for actionlint.
# Run: scripts/verify.sh script-tests scripts/actionlint.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"

work=$(mktemp -d "${TMPDIR:-/tmp}/actionlint-test.XXXXXXXX") \
  || { echo 'could not create a temp dir' >&2; exit 1; }
trap 'rm -rf "$work"' EXIT

mkdir -p "$work/bin" "$work/repo/scripts" "$work/repo/.github/workflows" "$work/repo/.github/actions/lfs"
cp "$here/actionlint.sh" "$work/repo/scripts/"
sha=0123456789abcdef0123456789abcdef01234567
{
  printf '      - uses: actions/checkout@%s # v6.1.0\n' "$sha"
  printf '      - uses: actions/setup-dotnet@%s # v11.0.2\n' "$sha"
  printf '      - uses: someone/unknown@%s # v3\n' "$sha"
  printf '      - uses: ./.github/actions/lfs\n'
} >"$work/repo/.github/workflows/ci.yml"
printf '      - uses: actions/checkout@%s # v6.1.0\n' "$sha" >"$work/repo/.github/workflows/other.yaml"
printf 'name: lfs\n' >"$work/repo/.github/actions/lfs/action.yml"
printf 'self-hosted-runner: {}\n' >"$work/repo/.github/actionlint.yaml"
before=$(cat "$work/repo/.github/workflows/ci.yml")
cat >"$work/bin/actionlint" <<'EOF'
#!/usr/bin/env bash
if [ "${!#}" = - ]; then
  sed -nE 's/^.*uses: ([^,]+),.*$/\1/p' | while read -r action; do
    case "$action" in
      actions/checkout@v[56]|actions/setup-dotnet@v9|actions/setup-dotnet@v10) echo "<stdin>:1:1: input \"no-such-input\" is not defined in action \"$action\". available inputs are \"path\" [action]" ;;
      actions/*) echo "<stdin>:1:1: the runner of \"$action\" action is too old to run on GitHub Actions. [action]" ;;
    esac
  done
  exit 1
fi
echo "arguments: $*"
echo "shellcheck: $SHELLCHECK_OPTS"
[ -d .git ] && find .github -type f | sort
cat .github/workflows/ci.yml .github/workflows/other.yaml
exit "${LINT_STATUS:-3}"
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
assert_contains 'a major newer than those it knows is read as the newest it knows' 'uses: actions/setup-dotnet@v10' "$out"
assert_contains 'and said to be' "actionlint doesn't know actions/setup-dotnet@v11: read as v10." "$out"
assert_contains 'an action it does not know keeps its major' 'uses: someone/unknown@v3' "$out"
assert_contains 'and is named' "actionlint doesn't know someone/unknown@v3: its inputs go unchecked." "$out"
assert_lacks 'one it knows is not' "actionlint doesn't know actions/checkout" "$out"
assert_lacks 'no pin is left, in a .yaml workflow either' "$sha" "$out"
assert_contains 'the local actions and the settings are there, and nothing else' \
  $'.github/actionlint.yaml\n.github/actions/lfs/action.yml\n.github/workflows/ci.yml\n.github/workflows/other.yaml\n      -' "$out"

echo "a use it can't read"

ci="$work/repo/.github/workflows/ci.yml"
lint_with() { printf '%s\n' "$before" "$1" >"$ci"; LINT_STATUS="${2:-0}" "$work/repo/scripts/actionlint.sh" 2>&1; }
out=$(LINT_STATUS=0 "$work/repo/scripts/actionlint.sh" 2>&1); status=$?
assert_eq 'pins and local actions pass' 0 "$status"
assert_lacks 'and none is named' 'not written as' "$out"
for use in "- uses: 'actions/checkout@$sha' # v6.1.0" "- uses: \"actions/checkout@$sha\" # v6.1.0" "- uses: actions/checkout@$sha  # v6.1.0" \
  "- uses:  actions/checkout@$sha # v6.1.0" "- uses: actions/checkout@$sha # 6.1.0" "- uses: actions/checkout@$sha" '- uses: actions/checkout@v6' \
  "- { uses: actions/checkout@v6 }" "- { name: x, uses: actions/checkout@v6 }" "- 'uses': actions/checkout@v6" "  uses: actions/checkout@v6"; do
  out=$(lint_with "      $use"); status=$?
  assert_eq "\`$use\` fails" 1 "$status"
  assert_contains 'and is named with its place' ".github/workflows/ci.yml:5:      $use  <- not written as" "$out"
done
out=$(lint_with '      - uses: actions/checkout@v6' 4); status=$?
assert_eq "actionlint's own failure keeps its exit code" 4 "$status"
for use in '- uses: ./.github/actions/lfs # why' '- uses: "./.github/actions/lfs"' '- run: echo "one, uses: two"'; do
  out=$(lint_with "      $use"); status=$?
  assert_eq "\`$use\` passes" 0 "$status"
done
out=$(lint_with '      # uses: actions/checkout@v6'); status=$?
assert_eq 'a comment is no use' 0 "$status"
printf '%s\n' "$before" >"$ci"

echo "what it leaves"

assert_eq 'the checkout is unchanged' "$before" "$(cat "$work/repo/.github/workflows/ci.yml")"
assert_eq 'the copy is gone' '' "$(ls -A "$TMPDIR")"

finish_tests
