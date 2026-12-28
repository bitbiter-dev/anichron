#!/usr/bin/env bash
# Tests for derive.sh. Run: scripts/verify.sh script-tests scripts/derive.test.sh
#
# These assert the script's contract (regenerate, detect staleness, repair) on a copy of the
# script in a throwaway repository, with a fake `dotnet`. Whether the committed documents match
# the code is CI's `scripts/derive.sh <kind> --check`.
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/derive.sh"
checkout="$(cd "$here/.." && pwd)"
schema_before=$(cat "$checkout/docs/schema.sql")
openapi_before=$(cat "$checkout/docs/openapi/v1.json")

scratch=$(mktemp -d "${TMPDIR:-/tmp}/derive-test.XXXXXXXX") || exit 2
trap 'rm -rf "$scratch"' EXIT

repo="$scratch/repo"
copy="$repo/scripts/derive.sh"
mkdir -p "$repo/scripts" "$repo/docs/openapi" "$scratch/bin"
cp "$script" "$copy"
printf 'CREATE TABLE t (id int);\n' >"$repo/docs/schema.sql"
printf '{"openapi": "3.1.1"}\n' >"$repo/docs/openapi/v1.json"
git -C "$repo" init -q
git -C "$repo" add .
git_as_mira -C "$repo" commit -q -m base

# fake_dotnet: stdin is the body run for `dotnet ef ...` (prints the schema) and
# `dotnet run ...` (writes the document to its last argument); `dotnet tool run` succeeds.
fake_dotnet() {
  { printf '#!/usr/bin/env bash\n[ "$1 $2" = "tool run" ] && exit 0\n'; cat; } >"$scratch/bin/dotnet"
  chmod +x "$scratch/bin/dotnet"
}
derive() { PATH="$scratch/bin:$PATH" "$copy" "$@"; }

# generates <schema text> <openapi text>: a fake dotnet deriving these.
generates() {
  printf 'case "$1" in\n  ef) printf %%s %q ;;\n  run) printf %%s %q >"${!#}" ;;\nesac\n' "$1" "$2" | fake_dotnet
}
current() { generates $'CREATE TABLE t (id int);\n' $'{"openapi": "3.1.1"}\n'; }

echo "usage"

assert_eq "the script is executable" 'yes' "$([ -x "$script" ] && echo yes || echo no)"
current
assert_exit "no kind prints usage" 2 'usage:' derive
assert_exit "an unknown kind prints usage" 2 'usage:' derive tables
assert_exit "an unknown flag prints usage" 2 'usage:' derive schema --fix
assert_exit "a third argument prints usage" 2 'usage:' derive schema --check extra

# contract <kind> <target> <source> <changed schema> <changed openapi> <changed needle>
contract() {
  local kind="$1" doc="$repo/$2" source="$3" changed_schema="$4" changed_openapi="$5" needle="$6"
  local side committed out status
  side="$(dirname "$doc")/.$(basename "$doc").derived"
  committed=$(cat "$doc")
  current

  echo "$kind: regenerate"

  out=$(derive "$kind" 2>&1); status=$?
  assert_eq "regenerating succeeds" '0' "$status"
  assert_contains "it says what it did" "regenerated from $source" "$out"
  assert_eq "and the committed file already matched" "$committed" "$(cat "$doc")"
  assert_contains "and reports nothing to commit" 'No change' "$out"

  echo "$kind: --check"

  out=$(derive "$kind" --check 2>&1); status=$?
  assert_eq "--check passes against a current file" '0' "$status"
  assert_contains "and says so" 'is current' "$out"
  assert_eq "and leaves no comparison file behind" 'no' "$([ -e "$side" ] && echo yes || echo no)"

  printf 'deliberate drift\n' >>"$doc"
  out=$(derive "$kind" --check 2>&1); status=$?
  assert_eq "--check fails against a stale file" '1' "$status"
  assert_contains "names the file" "$2 is stale" "$out"
  assert_contains "shows the drift rather than only announcing it" '-deliberate drift' "$out"
  assert_contains "says how to fix it" "scripts/derive.sh $kind" "$out"
  assert_contains "and does not repair the file itself" 'deliberate drift' "$(cat "$doc")"

  echo "$kind: repair"

  out=$(derive "$kind" 2>&1)
  assert_eq "regenerating restores the file exactly" "$committed" "$(cat "$doc")"
  assert_contains "and reports nothing to commit, since it now matches HEAD" 'No change' "$out"

  echo "$kind: a changed source"

  generates "$changed_schema" "$changed_openapi"
  out=$(derive "$kind" 2>&1)
  assert_contains "regenerating writes the new document" "$needle" "$(cat "$doc")"
  assert_contains "and says it changed" 'The file CHANGED' "$out"
  printf '%s\n' "$committed" >"$doc"

  echo "$kind: a failed derivation"

  fake_dotnet <<'FAKE'
[ "$1" = run ] && printf '{"partial":' >"${!#}"
echo 'error: the generator failed' >&2
exit 1
FAKE
  out=$(derive "$kind" 2>&1); status=$?
  assert_eq "regenerating fails" '1' "$status"
  assert_contains "and prints the tool's own error" 'error: the generator failed' "$out"
  assert_eq "and leaves the file as it was" "$committed" "$(cat "$doc")"
  assert_eq "and leaves no side file behind" 'no' "$([ -e "$side" ] && echo yes || echo no)"
}

contract schema docs/schema.sql 'the EF Core model' \
  $'CREATE TABLE t (id int);\nCREATE TABLE u (id int);\n' $'{"openapi": "3.1.1"}\n' 'CREATE TABLE u'
contract openapi docs/openapi/v1.json 'the API surface' \
  $'CREATE TABLE t (id int);\n' $'{"openapi": "3.1.1", "paths": {}}\n' '"paths": {}'

echo "schema: what dotnet ef needs"

fake_dotnet <<'FAKE'
[ "$1" = ef ] || exit 0
echo 'error: the build failed' >&2
exit 1
FAKE
assert_exit "a failed dotnet ef names the build it needs" 1 'dotnet build src/Anichron.Core' derive schema

printf '#!/usr/bin/env bash\n[ "$1 $2" = "tool run" ] && exit 1\necho "CREATE TABLE t (id int);"\n' >"$scratch/bin/dotnet"
assert_exit "a missing dotnet-ef says to restore the tools" 1 'dotnet tool restore' derive schema

echo "schema: a notice on stdout"

committed=$(cat "$repo/docs/schema.sql")
generates $'\n  The Entity Framework tools version \'1.0.0\' is older than that of the runtime \'2.0.0\'.\nCREATE TABLE t (id int);\n' ''
out=$(derive schema 2>&1); status=$?
assert_eq "regenerating rejects the notice" '1' "$status"
assert_contains "and says the first line is not SQL" 'not SQL' "$out"
assert_contains "and quotes it, past the blank line" 'The Entity Framework tools version' "$out"
assert_eq "and leaves the file as it was" "$committed" "$(cat "$repo/docs/schema.sql")"
assert_eq "and leaves no side file behind" 'no' "$([ -e "$repo/docs/.schema.sql.derived" ] && echo yes || echo no)"

generates $'\n   CREATE TABLE t (id int);\n' ''
assert_exit "an indented first statement is SQL" 0 'regenerated' derive schema

echo "the checkout"

assert_eq "its docs/schema.sql is untouched" "$schema_before" "$(cat "$checkout/docs/schema.sql")"
assert_eq "its docs/openapi/v1.json is untouched" "$openapi_before" "$(cat "$checkout/docs/openapi/v1.json")"

finish_tests
