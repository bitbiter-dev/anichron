#!/usr/bin/env bash
# Tests for derive-openapi.sh. Run: scripts/derive-openapi.test.sh
#
# These assert the script's contract (regenerate, detect staleness, repair) on a copy of the
# script in a throwaway repository, with a fake `dotnet`. Whether docs/openapi/v1.json matches
# the API is CI's `scripts/derive-openapi.sh --check`; ApiDocumentTests covers its routes.
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/derive-openapi.sh"
checkout_doc="$(cd "$here/.." && pwd)/docs/openapi/v1.json"
checkout_before=$(cat "$checkout_doc")

scratch=$(mktemp -d "${TMPDIR:-/tmp}/derive-openapi-test.XXXXXXXX") || exit 2
trap 'rm -rf "$scratch"' EXIT

repo="$scratch/repo"
copy="$repo/scripts/derive-openapi.sh"
doc="$repo/docs/openapi/v1.json"
side="$repo/docs/openapi/.v1.json.derived"
mkdir -p "$repo/scripts" "$repo/docs/openapi" "$scratch/bin"
cp "$script" "$copy"
printf '{"openapi": "3.1.1"}\n' >"$doc"
cp "$doc" "$scratch/committed"
git -C "$repo" init -q
git -C "$repo" add .
git -C "$repo" -c user.name=mira -c user.email=mira@example.org commit -q -m base

# fake_dotnet: stdin is the body run for `dotnet run ...`, whose last argument is the output path.
fake_dotnet() {
  { printf '#!/usr/bin/env bash\n'; cat; } >"$scratch/bin/dotnet"
  chmod +x "$scratch/bin/dotnet"
}
derive() { PATH="$scratch/bin:$PATH" "$copy" "$@"; }

fake_dotnet <<'FAKE'
printf '{"openapi": "3.1.1"}\n' >"${!#}"
FAKE

echo "regenerate"

assert_eq "the script is executable" 'yes' "$([ -x "$script" ] && echo yes || echo no)"

out=$(derive 2>&1); status=$?
assert_eq "regenerating succeeds" '0' "$status"
assert_contains "it says what it did" 'regenerated from the API surface' "$out"
assert_eq "and the committed file already matched the API" "$(cat "$scratch/committed")" "$(cat "$doc")"
assert_contains "and reports nothing to commit" 'No change' "$out"

echo "--check"

out=$(derive --check 2>&1); status=$?
assert_eq "--check passes against a current file" '0' "$status"
assert_contains "and says so" 'is current' "$out"
assert_eq "and leaves no comparison file behind" 'no' "$([ -e "$side" ] && echo yes || echo no)"

printf '{"deliberate": "drift"}\n' >"$doc"
out=$(derive --check 2>&1); status=$?
assert_eq "--check fails against a stale file" '1' "$status"
assert_contains "names the file" 'docs/openapi/v1.json is stale' "$out"
assert_contains "shows the drift rather than only announcing it" 'deliberate' "$out"
assert_contains "says how to fix it" 'scripts/derive-openapi.sh' "$out"
assert_eq "and does not repair the file itself" '{"deliberate": "drift"}' "$(cat "$doc")"

echo "repair"

out=$(derive 2>&1)
assert_eq "regenerating restores the file exactly" "$(cat "$scratch/committed")" "$(cat "$doc")"
assert_contains "and reports nothing to commit, since it now matches HEAD" 'No change' "$out"

echo "a changed API"

fake_dotnet <<'FAKE'
printf '{"openapi": "3.1.1", "paths": {}}\n' >"${!#}"
FAKE
out=$(derive 2>&1)
assert_eq "regenerating writes the new document" '{"openapi": "3.1.1", "paths": {}}' "$(cat "$doc")"
assert_contains "and says it changed" 'The file CHANGED' "$out"
cp "$scratch/committed" "$doc"

echo "a failed derivation"

fake_dotnet <<'FAKE'
printf '{"partial":' >"${!#}"
echo 'error: the generator failed' >&2
exit 1
FAKE
derive >/dev/null 2>&1; status=$?
assert_eq "regenerating fails" '1' "$status"
assert_eq "and leaves the file as it was" 'yes' "$(cmp -s "$scratch/committed" "$doc" && echo yes || echo no)"
assert_eq "and leaves no side file behind" 'no' "$([ -e "$side" ] && echo yes || echo no)"

echo "the checkout"

assert_eq "its docs/openapi/v1.json is untouched" "$checkout_before" "$(cat "$checkout_doc")"

finish_tests
