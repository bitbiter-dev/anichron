#!/usr/bin/env bash
# Tests for derive-db-docs.sh. Run: scripts/derive-db-docs.test.sh
#
# These assert the script's contract (regenerate, detect staleness, repair) on a copy of the
# script in a throwaway repository, with a fake `dotnet`. Whether docs/schema.sql matches the
# model is CI's `scripts/derive-db-docs.sh --check`.
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/derive-db-docs.sh"
checkout_doc="$(cd "$here/.." && pwd)/docs/schema.sql"
checkout_before=$(cat "$checkout_doc")

scratch=$(mktemp -d "${TMPDIR:-/tmp}/derive-db-docs-test.XXXXXXXX") || exit 2
trap 'rm -rf "$scratch"' EXIT

repo="$scratch/repo"
copy="$repo/scripts/derive-db-docs.sh"
doc="$repo/docs/schema.sql"
side="$repo/docs/.schema.sql.derived"
mkdir -p "$repo/scripts" "$repo/docs" "$scratch/bin"
cp "$script" "$copy"
printf 'CREATE TABLE t (id int);\n' >"$doc"
cp "$doc" "$scratch/committed"
git -C "$repo" init -q
git -C "$repo" add .
git -C "$repo" -c user.name=mira -c user.email=mira@example.org commit -q -m base

# fake_dotnet: stdin is the body run for `dotnet ef ...`; `dotnet tool run` succeeds.
fake_dotnet() {
  { printf '#!/usr/bin/env bash\n[ "$1 $2" = "tool run" ] && exit 0\n'; cat; } >"$scratch/bin/dotnet"
  chmod +x "$scratch/bin/dotnet"
}
derive() { PATH="$scratch/bin:$PATH" "$copy" "$@"; }

fake_dotnet <<'FAKE'
echo 'CREATE TABLE t (id int);'
FAKE

echo "regenerate"

assert_eq "the script is executable" 'yes' "$([ -x "$script" ] && echo yes || echo no)"

out=$(derive 2>&1); status=$?
assert_eq "regenerating succeeds" '0' "$status"
assert_contains "it says what it did" 'regenerated from the EF Core model' "$out"
assert_eq "and the committed file already matched the model" "$(cat "$scratch/committed")" "$(cat "$doc")"
assert_contains "and reports nothing to commit" 'No change' "$out"

echo "--check"

out=$(derive --check 2>&1); status=$?
assert_eq "--check passes against a current file" '0' "$status"
assert_contains "and says so" 'is current' "$out"

printf '\n-- deliberate drift\n' >>"$doc"
out=$(derive --check 2>&1); status=$?
assert_eq "--check fails against a stale file" '1' "$status"
assert_contains "names the file" 'docs/schema.sql is stale' "$out"
assert_contains "shows the drift rather than only announcing it" 'deliberate drift' "$out"
assert_contains "says how to fix it" 'scripts/derive-db-docs.sh' "$out"
assert_contains "and does not repair the file itself" 'deliberate drift' "$(cat "$doc")"

echo "repair"

out=$(derive 2>&1)
assert_eq "regenerating restores the file exactly" "$(cat "$scratch/committed")" "$(cat "$doc")"
assert_contains "and reports nothing to commit, since it now matches HEAD" 'No change' "$out"

echo "a changed model"

fake_dotnet <<'FAKE'
printf 'CREATE TABLE t (id int);\nCREATE TABLE u (id int);\n'
FAKE
out=$(derive 2>&1)
assert_contains "regenerating writes the new schema" 'CREATE TABLE u' "$(cat "$doc")"
assert_contains "and says it changed" 'The file CHANGED' "$out"
cp "$scratch/committed" "$doc"

echo "a failed derivation"

fake_dotnet <<'FAKE'
echo 'error: the build failed' >&2
exit 1
FAKE
out=$(derive 2>&1); status=$?
assert_eq "regenerating fails" '1' "$status"
assert_contains "and prints dotnet ef's own error" 'error: the build failed' "$out"
assert_contains "and names the build it needs" 'dotnet build src/Anichron.Core' "$out"
assert_eq "and leaves the file as it was" 'yes' "$(cmp -s "$scratch/committed" "$doc" && echo yes || echo no)"
assert_eq "and leaves no side file behind" 'no' "$([ -e "$side" ] && echo yes || echo no)"

echo "a notice on stdout"

fake_dotnet <<'FAKE'
echo "The Entity Framework tools version '1.0.0' is older than that of the runtime '2.0.0'."
echo 'CREATE TABLE t (id int);'
FAKE
out=$(derive 2>&1); status=$?
assert_eq "regenerating rejects the notice" '1' "$status"
assert_contains "and says the first line is not SQL" 'not SQL' "$out"
assert_eq "and leaves the file as it was" 'yes' "$(cmp -s "$scratch/committed" "$doc" && echo yes || echo no)"
assert_eq "and leaves no side file behind" 'no' "$([ -e "$side" ] && echo yes || echo no)"

echo "the checkout"

assert_eq "its docs/schema.sql is untouched" "$checkout_before" "$(cat "$checkout_doc")"

finish_tests
