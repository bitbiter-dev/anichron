#!/usr/bin/env bash
# Tests for ui-mutation-promote.sh. Run: scripts/ui-mutation-promote.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
script="$here/ui-mutation-promote.sh"
failures=0

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }

work=$(mktemp -d "${TMPDIR:-/tmp}/ui-mutation-promote-test.XXXXXXXX") \
  || { echo 'could not create a temp dir' >&2; exit 1; }
trap 'rm -rf "$work"' EXIT

git_as_mira() { git -c user.name=mira -c user.email=mira@example.org "$@"; }

# A master with two commits: the first is where master's baseline was measured,
# the second (HEAD) changes README.md or, with `ui`, a UI file.
fixture() {
  local repo="$work/$1"
  mkdir -p "$repo/src/Anichron.UI/src" "$work/state/$1"
  echo 'export const a = 1;' > "$repo/src/Anichron.UI/src/a.ts"
  echo 'readme' > "$repo/README.md"
  git -C "$repo" init -q -b master
  git -C "$repo" add -A
  git_as_mira -C "$repo" commit -qm first
  case "$2" in
    ui) echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/a.ts" ;;
    setup) echo '{"name":"ui"}' > "$repo/src/Anichron.UI/package.json" ;;
    *) echo 'more' >> "$repo/README.md" ;;
  esac
  git -C "$repo" add -A
  git_as_mira -C "$repo" commit -qm second
  printf '%s' "$repo"
}

state() { printf '%s' "$work/state/$(basename "$1")"; }
first_of() { git -C "$1" rev-parse HEAD^; }

fingerprint_of() { (cd "$1" && "$here/ui-mutation-changed.sh" --fingerprint); }

# The pull request's artifact for HEAD's tree: absent, expired or present,
# measured under setup fingerprint <setup>: HEAD's by default, none for `-`.
pr_artifact() {
  local list
  list="$(state "$1")/ui-mutation-pr-$(git -C "$1" rev-parse 'HEAD^{tree}').list"
  case "$2" in
    none) ;;
    expired) echo '{"artifacts":[{"id":5,"expired":true}]}' > "$list" ;;
    *) echo '{"artifacts":[{"id":5,"expired":false}]}' > "$list"
       echo "$2" > "$(state "$1")/5.json"
       case "${3-}" in
         -) ;;
         '') fingerprint_of "$1" > "$(state "$1")/5.setup" ;;
         *) echo "$3" > "$(state "$1")/5.setup" ;;
       esac ;;
  esac
}

master_artifact() {
  printf '{"artifacts":[{"id":7,"expired":false,"workflow_run":{"head_branch":"master","head_sha":"%s"}}]}\n' \
    "$(first_of "$1")" > "$(state "$1")/ui-mutation-incremental.list"
  echo '{"from":"master"}' > "$(state "$1")/7.json"
}

check() {
  local label="$1" repo="$2" want="$3" want_file="$4" out status actual
  out=$(cd "$repo" && PATH="$here/fixtures/fake-gh:$PATH" GH_STATE="$(state "$repo")" "$script" 2>/dev/null); status=$?
  actual=$(cat "$repo/src/Anichron.UI/reports/stryker-incremental.json" 2>/dev/null || echo '<missing>')
  if [ "$status" -ne 0 ] || [ "$out" != "$want" ] || [ "$actual" != "$want_file" ]; then
    fail "$label" "exit 0, '$want', $want_file" "exit $status, '$out', $actual"
  else
    pass "$label"
  fi
}

echo 'ui-mutation-promote.sh'

repo=$(fixture promoted ui)
pr_artifact "$repo" '{"from":"pr"}'
master_artifact "$repo"
check "the pull request's artifact for the tree is promoted" "$repo" $'baseline=promoted\nfull=false\nmeasure=false' '{"from":"pr"}'

repo=$(fixture older-setup ui)
pr_artifact "$repo" '{"from":"pr"}' 0000000000000000000000000000000000000000
master_artifact "$repo"
check "a pull request's artifact measured under another setup falls back to master's" "$repo" \
  $'commit='"$(first_of "$repo")"$'\nbaseline=stale\nfull=false\nmeasure=true' '{"from":"master"}'

repo=$(fixture no-setup readme)
pr_artifact "$repo" '{"from":"pr"}' -
master_artifact "$repo"
check "a pull request's artifact that names no setup falls back to master's" "$repo" $'baseline=carried\nfull=false\nmeasure=false' '{"from":"master"}'

repo=$(fixture expired ui)
pr_artifact "$repo" expired
master_artifact "$repo"
check "an expired pull request artifact falls back to master's" "$repo" \
  $'commit='"$(first_of "$repo")"$'\nbaseline=stale\nfull=false\nmeasure=true' '{"from":"master"}'

repo=$(fixture carried readme)
pr_artifact "$repo" none
master_artifact "$repo"
check "master's baseline is carried when the UI files are the same" "$repo" $'baseline=carried\nfull=false\nmeasure=false' '{"from":"master"}'

repo=$(fixture stale ui)
pr_artifact "$repo" none
master_artifact "$repo"
check "master's baseline behind the UI files is stale, with its commit" "$repo" \
  $'commit='"$(first_of "$repo")"$'\nbaseline=stale\nfull=false\nmeasure=true' '{"from":"master"}'
recorded=$(cat "$repo/src/Anichron.UI/reports/stryker-incremental.commit" 2>/dev/null)
if [ "$recorded" = "$(first_of "$repo")" ]; then pass 'a stale baseline records its commit for the run'; else fail 'a stale baseline records its commit for the run' "$(first_of "$repo")" "$recorded"; fi

repo=$(fixture remeasure setup)
pr_artifact "$repo" '{"from":"pr"}'
master_artifact "$repo"
check "a push that changed the measurement setup is re-measured, not promoted" "$repo" $'baseline=remeasure\nfull=true\nmeasure=false' '<missing>'

repo=$(fixture unpublished-setup ui)
echo '{"name":"ui"}' > "$repo/src/Anichron.UI/package.json"
git -C "$repo" add -A && git_as_mira -C "$repo" commit -qm 'setup' && git -C "$repo" commit -q --allow-empty -m third
printf '{"artifacts":[{"id":7,"expired":false,"workflow_run":{"head_branch":"master","head_sha":"%s"}}]}\n' \
  "$(git -C "$repo" rev-parse HEAD~2)" > "$(state "$repo")/ui-mutation-incremental.list"
echo '{"from":"master"}' > "$(state "$repo")/7.json"
check "master's baseline from before an unpublished setup change is re-measured" "$repo" $'baseline=remeasure\nfull=true\nmeasure=false' '<missing>'

repo=$(fixture run-artifact ui)
pr_artifact "$repo" none
master_artifact "$repo"
echo '{"artifacts":[{"id":6,"expired":false,"workflow_run":{"id":600,"head_sha":"x"}}]}' > "$(state "$repo")/ui-mutation-run-7.list"
echo '{"from":"pr run"}' > "$(state "$repo")/6.json"
check "a pull request's run artifact is never promoted" "$repo" \
  $'commit='"$(first_of "$repo")"$'\nbaseline=stale\nfull=false\nmeasure=true' '{"from":"master"}'

repo=$(fixture missing ui)
pr_artifact "$repo" none
check 'no baseline anywhere is missing' "$repo" $'baseline=missing\nfull=true\nmeasure=false' '<missing>'

if [ "$failures" -gt 0 ]; then
  echo "$failures failure(s)"
  exit 1
fi
echo 'all passed'
