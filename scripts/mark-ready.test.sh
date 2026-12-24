#!/usr/bin/env bash
# Tests for mark-ready.sh. Run: scripts/mark-ready.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/mark-ready.sh"
work=$(mktemp -d "${TMPDIR:-/tmp}/mark-ready-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT

title='Stars survive a deletion'
complete=$'## First caller\n\nThe star button.\n\n## Design\n\nDesign: not needed because it reuses the lock.'
incomplete=$'## First caller\n\nThe star button.'
moved_back="Moved back to \`needs-triage\`: the Design part is missing."

issue() { # <labels as JSON names> <body> [comment]
  jq -n --arg title "$title" --argjson names "$1" --arg body "$2" --arg comment "${3:-}" \
    '{number: 5, title: $title, body: $body,
      labels: [$names[] | {name: .}],
      comments: (if $comment == "" then [] else [{body: $comment}] end)}'
}
runs() { # <status>... of runs on this issue, each beside one on another issue
  local status json='[]'
  for status in "$@"; do
    json=$(jq --arg title "$title" --arg status "$status" \
      '. + [{display_title: $title, status: $status}, {display_title: "Another issue", status: "queued"}]' <<<"$json")
  done
  jq '{workflow_runs: .}' <<<"$json"
}

setup() {
  rm -rf "$work/state"
  mkdir -p "$work/state"
  : >"$work/calls"
  echo '[{"event":"labeled","label":{"name":"ready-for-agent"},"created_at":"2026-01-01T00:00:00Z"},{"event":"labeled","label":{"name":"ready-for-agent"},"created_at":"2026-01-02T00:00:00Z"},{"event":"labeled","label":{"name":"bug"},"created_at":"2026-01-03T00:00:00Z"}]' \
    >"$work/state/issue-5.events"
}

mark() {
  GH_CALLS="$work/calls" GH_STATE="$work/state" MARK_READY_INTERVAL=0 MARK_READY_POLLS="${polls:-5}" \
    PATH="$here/fixtures/fake-gh:$PATH" "$script" "$@" 2>&1
}

calls() { cat "$work/calls"; }

echo 'mark-ready.sh'

setup
issue '["bug","needs-triage"]' "$complete" >"$work/state/issue-5.json.1"
issue '["bug","ready-for-agent"]' "$complete" >"$work/state/issue-5.json.2"
runs >"$work/state/issue-readiness.yml.runs.1"
runs queued >"$work/state/issue-readiness.yml.runs.2"
runs completed in_progress >"$work/state/issue-readiness.yml.runs.3"
runs completed completed >"$work/state/issue-readiness.yml.runs.4"
out=$(mark 5 --add-label alpha); status=$?
assert_ran 'a kept label passes' 0 '#5 is ready-for-agent' "$status" "$out"
assert_contains 'the state label is swapped and the extra options passed' \
  'issue edit 5 --add-label ready-for-agent --remove-label needs-triage --add-label alpha' "$(calls)"
assert_lacks 'a label that is no state stays' '--remove-label bug' "$(calls)"
assert_contains 'the runs are read since the last ready-for-agent label' \
  'actions/workflows/issue-readiness.yml/runs?created=>=2026-01-02T00:00:00Z' "$(calls)"
assert_eq 'it waits until every run on the issue has finished' 4 "$(grep -c 'actions/workflows' "$work/calls")"

setup
issue '["needs-design","ready-for-agent"]' "$complete" >"$work/state/issue-5.json"
runs completed >"$work/state/issue-readiness.yml.runs"
out=$(mark 5); status=$?
assert_ran 'an issue already labelled ready passes' 0 '#5 is ready-for-agent' "$status" "$out"
assert_contains 'every other state label goes' \
  'issue edit 5 --add-label ready-for-agent --remove-label needs-design' "$(calls)"
assert_contains 'a ready label is taken off first, so the bot runs again' \
  $'issue edit 5 --remove-label ready-for-agent\nissue edit 5 --add-label ready-for-agent' "$(calls)"

setup
issue '["needs-triage"]' "$complete" >"$work/state/issue-5.json.1"
issue '["needs-triage"]' "$complete" "$moved_back" >"$work/state/issue-5.json.2"
runs completed >"$work/state/issue-readiness.yml.runs"
out=$(mark 5); status=$?
assert_ran 'a moved-back issue fails' 1 'the bot moved #5 back' "$status" "$out"
assert_contains "it prints the bot's comment" "$moved_back" "$out"

setup
issue '["needs-triage"]' "$incomplete" >"$work/state/issue-5.json"
out=$(mark 5); status=$?
assert_ran 'a missing part fails' 1 'Design: a "## Design" section' "$status" "$out"
assert_lacks 'no label changes before the body passes' 'issue edit' "$(calls)"

setup
issue '["needs-triage"]' "$complete" >"$work/state/issue-5.json"
runs queued >"$work/state/issue-readiness.yml.runs"
out=$(polls=3 mark 5); status=$?
assert_ran 'a run that never finishes fails' 1 'no Issue readiness run on #5 finished' "$status" "$out"
assert_eq 'it stops after its polls' 3 "$(grep -c 'actions/workflows' "$work/calls")"

setup
issue '["needs-triage"]' "$complete" >"$work/state/issue-5.json"
runs >"$work/state/issue-readiness.yml.runs"
out=$(polls=2 mark 5); status=$?
assert_ran 'no run at all fails' 1 'no Issue readiness run on #5 finished' "$status" "$out"

setup
issue '["needs-triage"]' "$complete" >"$work/state/issue-5.json"
echo '[]' >"$work/state/issue-5.events"
out=$(mark 5); status=$?
assert_ran 'a missing label event fails' 1 'no ready-for-agent label event' "$status" "$out"

assert_exit 'no issue is a usage error' 2 'usage:' "$script"
assert_exit 'an option for an issue is a usage error' 2 'usage:' "$script" --add-label alpha

finish_tests
