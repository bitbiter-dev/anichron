#!/usr/bin/env bash
# Tests for arch-review-due.sh. Run: scripts/verify.sh script-tests scripts/arch-review-due.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/arch-review-due.sh"
work=$(mktemp -d "${TMPDIR:-/tmp}/arch-review-due-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT

# repo <commits-by-mira> <commits-by-dependabot> [ref under refs/] [commits-by-an-app-bot]
repo() {
  local dir="$work/repo" i
  rm -rf "$dir"
  git init -q "$dir"
  git -C "$dir" -c user.name=mira -c user.email=mira@example.org commit -q --allow-empty -m base
  [ -n "${3:-}" ] && git -C "$dir" update-ref "refs/$3" HEAD
  for ((i = 0; i < $1; i++)); do
    git -C "$dir" -c user.name=mira -c user.email=mira@example.org commit -q --allow-empty -m "change $i"
  done
  for ((i = 0; i < $2; i++)); do
    git -C "$dir" -c 'user.name=dependabot[bot]' -c user.email=bot@example.org commit -q --allow-empty -m "bump $i"
  done
  for ((i = 0; i < ${4:-0}; i++)); do
    git -C "$dir" -c 'user.name=mira-renovate[bot]' -c user.email=app@example.org commit -q --allow-empty -m "routine $i"
  done
}

run() {
  : >"$work/calls"
  : >"$work/body"
  printf '%s' "${1:-[]}" >"$work/open"
  (cd "$work/repo" && GH_CALLS="$work/calls" GH_OPEN="$work/open" GH_BODY="$work/body" PATH="$here/fixtures/fake-gh:$PATH" "$script" 3 2>&1)
}

expect() {
  assert_ran "$1" "$2" "$3" "$6" "$5"
  assert_contains "$1: its gh calls" "$4" "$(cat "$work/calls")"
}

others='{"number":5,"title":"Architecture review due (9 PRs)","author":{"login":"someone"}}'
ours='{"number":6,"title":"Another issue","author":{"login":"app/github-actions"}},{"number":7,"title":"Architecture review due (3 PRs since arch-review/2026-10-16)","author":{"login":"app/github-actions"}}'

echo 'arch-review-due.sh'

repo 2 0 arch-review/2026-10-16
out=$(run); status=$?
expect 'below the threshold opens nothing' 0 '2 PRs since arch-review/2026-10-16' '' "$out" "$status"
[ -s "$work/calls" ] && fail 'below the threshold calls no gh' 'no gh calls' "$(cat "$work/calls")"

repo 2 5 arch-review/2026-10-16
out=$(run); status=$?
expect 'Dependabot commits are not counted' 0 '2 PRs since' '' "$out" "$status"

repo 2 0 arch-review/2026-10-16 4
out=$(run); status=$?
expect "an App bot's commits are not counted" 0 '2 PRs since' '' "$out" "$status"

repo 3 0 arch-review/2026-10-16
out=$(run); status=$?
expect 'at the threshold opens a high-priority issue' 0 'opened' \
  'issue create --title Architecture review due (3 PRs since arch-review/2026-10-16) --label ready-for-agent --label high-priority' "$out" "$status"
if [[ "$(cat "$work/body")" != *'`arch-review/2026-10-16`'* ]]; then
  fail 'the body names the last review' 'a body containing `arch-review/2026-10-16`' "$(cat "$work/body")"
elif [[ "$(cat "$work/body")" == *'3 PRs'* ]]; then
  fail 'only the title carries the count' 'a body without the count' "$(cat "$work/body")"
else
  pass 'only the title carries the count'
fi

repo 4 0 arch-review/2026-10-16
out=$(run "[$others,$ours]"); status=$?
expect 'above it with one open, the count is updated' 0 'updated #7' \
  'issue edit 7 --title Architecture review due (4 PRs since arch-review/2026-10-16)' "$out" "$status"
[[ "$(cat "$work/calls")" == *'issue create'* ]] && fail 'an open issue is not duplicated' 'no issue create' "$(cat "$work/calls")"

out=$(run "[$others]"); status=$?
expect "another account's issue is not the open one" 0 'opened' 'issue create --title Architecture review due (4 PRs' "$out" "$status"
[[ "$(cat "$work/calls")" == *'issue edit'* ]] && fail "another account's issue is not edited" 'no issue edit' "$(cat "$work/calls")"

repo 1 0 arch-review/2026-01-01
git -C "$work/repo" update-ref refs/arch-review/2026-10-16 HEAD
git -C "$work/repo" -c user.name=mira -c user.email=mira@example.org commit -q --allow-empty -m after
out=$(run); status=$?
expect 'counting starts at the newest ref' 0 '1 PRs since arch-review/2026-10-16' '' "$out" "$status"

repo 1 0 arch-review/2026-10-16.9
git -C "$work/repo" update-ref refs/arch-review/2026-10-16 HEAD^
git -C "$work/repo" update-ref refs/arch-review/2026-10-16.10 HEAD
out=$(run); status=$?
expect "a day's tenth review is newer than its ninth" 0 '0 PRs since arch-review/2026-10-16.10' '' "$out" "$status"

repo 1 0
git -C "$work/repo" tag arch-review/2026-10-16
out=$(run); status=$?
expect 'a leftover tag is no marker, so none is a usage error' 2 'no refs/arch-review/* ref' '' "$out" "$status"

repo 3 0 arch-review/2026-10-16
: >"$work/calls"
out=$(cd "$work/repo" && GH_CALLS="$work/calls" PATH="$here/fixtures/fake-gh:$PATH" "$script" 2>&1); status=$?
expect 'no threshold is a usage error' 2 'usage: scripts/arch-review-due.sh <threshold>' '' "$out" "$status"
[ -s "$work/calls" ] && fail 'no threshold calls no gh' 'no gh calls' "$(cat "$work/calls")"

finish_tests
