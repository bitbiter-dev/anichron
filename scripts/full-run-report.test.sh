#!/usr/bin/env bash
# Tests for full-run-report.sh. Run: scripts/verify.sh script-tests scripts/full-run-report.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/full-run-report.sh"
work=$(mktemp -d "${TMPDIR:-/tmp}/full-run-report-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT

bot='"author":{"login":"app/github-actions"}'
open_issues='[{"number":12,"title":"Full run failed: Weekly full run","author":{"login":"someone"}},{"number":3,"title":"Full run failed: CI on master",'"$bot"'},{"number":9,"title":"Full run failed: Weekly full run",'"$bot"'}]'
others_issue='[{"number":12,"title":"Full run failed: Weekly full run","author":{"login":"someone"}}]'
red='{"url":"https://ci/42","jobs":[{"name":"Coverage","conclusion":"success"},{"name":"UI sweep","conclusion":"failure"},{"name":"Backend sweep","conclusion":"cancelled"},{"name":"Publish quality reports","conclusion":"skipped"},{"name":"Report the outcome","conclusion":""}]}'
green='{"url":"https://ci/42","jobs":[{"name":"Coverage","conclusion":"success"},{"name":"Publish quality reports","conclusion":"skipped"},{"name":"Report the outcome","conclusion":""}]}'

run() {
  : >"$work/calls"
  printf '%s' "$1" >"$work/open"
  printf '%s' "$2" >"$work/jobs"
  GH_CALLS="$work/calls" GH_OPEN="$work/open" GH_JOBS="$work/jobs" PATH="$here/fixtures/fake-gh:$PATH" \
    "$script" 'Weekly full run' 42 mira 2>&1
}

expect() { assert_ran "$1" "$2" '' "$5" "$4"; assert_contains "$1: its gh calls" "$3" "$(cat "$work/calls")"; }

echo 'full-run-report.sh'

out=$(run '[]' "$red"); status=$?
expect 'a failed run opens an assigned high-priority issue' 0 \
  "issue create --title Full run failed: Weekly full run --label ready-for-agent --label high-priority --label skips-queue --milestone Engineering Process --assignee mira" "$out" "$status"
expect 'the issue lists the failed and cancelled jobs' 0 $'- `UI sweep`: failure\n- `Backend sweep`: cancelled' "$out" "$status"
expect 'the issue links the run' 0 'The full run https://ci/42 failed' "$out" "$status"
if grep -qE '`(Coverage|Publish quality reports|Report the outcome)`' "$work/calls"; then
  fail 'passed, skipped and running jobs are not listed' 'only the failed jobs' "$(cat "$work/calls")"
else
  pass 'passed, skipped and running jobs are not listed'
fi
expect 'the issue carries the readiness parts' 0 $'## First caller\n\nThe next run of Weekly full run. The PR with the fix closes this issue.' "$out" "$status"

out=$(run "$open_issues" "$red"); status=$?
expect 'an open issue gets a comment' 0 'issue comment 9 --body-file -' "$out" "$status"
[[ "$(cat "$work/calls")" == *'issue create'* ]] && fail 'an open issue is not duplicated' 'no issue create' "$(cat "$work/calls")"

out=$(run "$open_issues" "$green"); status=$?
expect 'a passing run closes its open issue' 0 'issue close 9 --comment Passed again: https://ci/42' "$out" "$status"
[[ "$(cat "$work/calls")" == *'issue close 3'* ]] && fail "another source's issue stays open" 'no close of #3' "$(cat "$work/calls")"

out=$(run "$others_issue" "$red"); status=$?
expect "a failed run opens its own issue beside another account's" 0 'issue create --title Full run failed: Weekly full run' "$out" "$status"
[[ "$(cat "$work/calls")" == *'issue comment'* ]] && fail "another account's issue gets no comment" 'no issue comment' "$(cat "$work/calls")"

out=$(run "$others_issue" "$green"); status=$?
expect "a passing run leaves another account's issue open" 0 'issue list' "$out" "$status"
[[ "$(cat "$work/calls")" == *'issue close'* ]] && fail "another account's issue is not closed" 'no issue close' "$(cat "$work/calls")"

out=$(run '[]' "$green"); status=$?
if [ "$status" -eq 0 ] && [[ "$out" == 'passed: Weekly full run' ]] && ! grep -qE 'issue (create|close|comment)' "$work/calls"; then
  pass 'a passing run with no open issue does nothing'
else
  fail 'a passing run with no open issue does nothing' 'only the list call' "$out / $(cat "$work/calls")"
fi

: >"$work/calls"
out=$(GH_CALLS="$work/calls" PATH="$here/fixtures/fake-gh:$PATH" "$script" 'Weekly full run' 42 2>&1); status=$?
expect 'a missing argument is a usage error' 2 '' "$out" "$status"

finish_tests
