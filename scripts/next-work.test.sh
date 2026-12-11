#!/usr/bin/env bash
# Tests for next-work.sh. Run: scripts/next-work.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
script="$here/next-work.sh"
failures=0
work=$(mktemp -d "${TMPDIR:-/tmp}/next-work-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }

mkdir -p "$work/bin"
cat >"$work/bin/gh" <<'EOF'
#!/usr/bin/env bash
case "$*" in
  *graphql*) cat "$work_dir/page1.json" "$work_dir/page2.json" ;;
  *milestones*) cat "$work_dir/milestones.json" ;;
  'pr list'*) cat "$work_dir/prs.json" ;;
  *) exit 1 ;;
esac
EOF
cat >"$work/bin/git" <<'EOF'
#!/usr/bin/env bash
case "$*" in
  *'worktree list --porcelain') printf 'worktree /repo\nHEAD 1\nbranch refs/heads/master\n\nworktree /repo/.claude/worktrees/a\nHEAD 2\nbranch refs/heads/feat/306-307-later\n\nworktree /repo/.claude/worktrees/b\nHEAD 3\ndetached\n' ;;
  *) exit 1 ;;
esac
EOF
chmod +x "$work/bin/gh" "$work/bin/git"

issue() {
  jq -n --argjson n "$1" --arg labels "$2" --arg body "$3" --argjson comments "${4:-[]}" --argjson deps "${5:-[0,0]}" '{
    number: $n, title: "Issue \($n)", body: $body,
    labels: {nodes: [$labels | split(",")[] | select(. != "") | {name: .}]},
    milestone: {title: "Epic 6: Admin UI"},
    assignees: {nodes: (if $n == 308 then [{login: "mira"}] else [] end)},
    issueDependenciesSummary: {blockedBy: $deps[0], blocking: $deps[1]},
    parent: (if $n == 301 then {number: 300} else null end),
    subIssues: {nodes: (if $n == 300 then [{number: 301, state: "OPEN"}, {number: 299, state: "CLOSED"}] else [] end)},
    comments: {nodes: $comments}
  }'
}

page() { jq -s '{data: {repository: {issues: {pageInfo: {hasNextPage: false, endCursor: null}, nodes: .}}}}'; }

ready_body=$'Wanted.\n\n## First caller\n\nThe admin screen.\n\n## Design\n\nDesign: not needed because it is a copy change.'
note_then_decision='[
  {"createdAt": "2026-01-01T00:00:00Z", "body": "## Design note\n\n**Hard to reverse:** the public contract."},
  {"createdAt": "2026-01-02T00:00:00Z", "body": "## Decision\n\nThe API writes it."}
]'
two_notes='[
  {"createdAt": "2026-01-01T00:00:00Z", "body": "## Design note\n\n**Hard to reverse:** the schema."},
  {"createdAt": "2026-01-02T00:00:00Z", "body": "## Decision\n\nThe new table."},
  {"createdAt": "2026-01-03T00:00:00Z", "body": "## Design note (revised)\n\n**Hard to reverse:** nothing."},
  {"createdAt": "2026-01-04T00:00:00Z", "body": "Design approved: the options are real."}
]'
approval_before_note='[
  {"createdAt": "2026-01-01T00:00:00Z", "body": "Design approved: an earlier note."},
  {"createdAt": "2026-01-02T00:00:00Z", "body": "## Design note\n\n**Hard to reverse:** nothing."}
]'
open_questions='[{"createdAt": "2026-01-01T00:00:00Z", "body": "## Open questions\n\n1. Which table?"}]'
answered_questions='[
  {"createdAt": "2026-01-01T00:00:00Z", "body": "## Open questions\n\n1. Which table?"},
  {"createdAt": "2026-01-02T00:00:00Z", "body": "## Decision\n\nThe new table."}
]'
objection='[{"createdAt": "2026-01-01T00:00:00Z", "body": "## Objection\n\n**Asked to:** add a flag."}]'
answered_objection='[
  {"createdAt": "2026-01-01T00:00:00Z", "body": "## Objection\n\n**Asked to:** add a flag."},
  {"createdAt": "2026-01-02T00:00:00Z", "body": "## Decision\n\nNo flag."}
]'
long_body=$(printf 'x%.0s' $(seq 1 2500))

{
  issue 300 'ready-for-agent' 'Wanted, nothing else.' '[]' '[1,2]'
  issue 301 'ready-for-agent,alpha' "$ready_body"
  issue 302 'needs-design,v1.10' 'Needs a note.' "$note_then_decision"
} | page >"$work/page1.json"
{
  issue 303 'needs-design,v1.2' 'Revised.' "$two_notes"
  issue 304 'needs-triage,needs-design,rc' 'Both.' "$open_questions"
  issue 305 'needs-triage,v2.0' "$long_body" "$objection"
  issue 306 'idea' 'Later.'
  issue 307 'needs-design,v1.2,alpha' 'Next line.' "$approval_before_note"
  issue 308 'ready-for-human' 'By hand.'
  issue 309 'enhancement,v1' 'No state yet.' "$answered_objection"
  issue 310 'needs-triage' 'Answered.' "$answered_questions"
} | page >"$work/page2.json"
echo '[{"title": "Epic 6: Admin UI", "description": "Order: #301 → #302", "number": 6}]' >"$work/milestones.json"
echo '[
  {"number": 401, "title": "feat: closes by keyword", "headRefName": "closing", "closingIssuesReferences": [{"number": 301}]},
  {"number": 402, "title": "feat: named in the title (#302)", "headRefName": "named", "closingIssuesReferences": []},
  {"number": 403, "title": "docs: a note", "headRefName": "docs/303-note", "closingIssuesReferences": []},
  {"number": 404, "title": "feat: both (#301, #309)", "headRefName": "301-again", "closingIssuesReferences": [{"number": 301}]},
  {"number": 405, "title": "chore(deps): Bump, after #304 (#9)", "headRefName": "dependabot/npm-3004a", "closingIssuesReferences": []}
]' >"$work/prs.json"

out=$(work_dir="$work" PATH="$work/bin:$PATH" "$script" --raw 2>&1); status=$?

check() {
  local label="$1" filter="$2" want="$3" got
  got=$(jq -c "$filter" <<<"$out" 2>&1)
  if [ "$got" = "$want" ]; then pass "$label"; else fail "$label" "$want" "$got"; fi
}

echo 'next-work.sh --raw'

if [ "$status" -eq 0 ]; then pass 'exits 0'; else fail 'exits 0' 0 "$status: $out"; fi
check 'issues from every page are listed' '[.issues[].number]' '[300,301,302,303,304,305,306,307,308,309,310]'
check 'an open PR closing or naming the issue shows it in progress' \
  '[.issues[] | select(.number >= 301 and .number <= 303) | .in_progress]' '[["PR #401","PR #404"],["PR #402"],["PR #403"]]'
check 'a worktree on a branch naming two issues shows both in progress' \
  '[.issues[] | select(.number == 306 or .number == 307) | .in_progress]' '[["worktree feat/306-307-later"],["worktree feat/306-307-later"]]'
check 'an assignee shows it in progress' '.issues[] | select(.number == 308) | .in_progress' '["assignee mira"]'
check 'nothing else is in progress' '[.issues[] | select(.in_progress != []) | .number]' '[301,302,303,306,307,308,309]'
check 'milestones keep their title and description only' '.milestones' '[{"title":"Epic 6: Admin UI","description":"Order: #301 → #302"}]'
check 'dependency counts are passed on' '.issues[] | select(.number == 300) | [.blocked_by, .blocking]' '[1,2]'
check 'a parent lists only its open children' '.issues[] | select(.number == 300) | .open_children' '[301]'
check 'a child names its parent' '.issues[] | select(.number == 301) | .parent' '300'
check 'an issue without a parent has none' '.issues[] | select(.number == 302) | [.parent, .open_children]' '[null,[]]'
check 'a ready issue missing its parts fails readiness' '.issues[] | select(.number == 300) | .readiness_ok' 'false'
check 'a ready issue with its parts passes readiness' '.issues[] | select(.number == 301) | .readiness_ok' 'true'
check 'a ready issue carries no body or note' '[.issues[] | select(.number == 300 or .number == 301) | has("body") or has("design_note")]' '[false,false]'
check 'a decision after the note settles it' '.issues[] | select(.number == 302) | .design_note' \
  '{"approved_after_note":false,"decided_after_note":true}'
check 'only the latest of two notes counts' '.issues[] | select(.number == 303) | .design_note' \
  '{"approved_after_note":true,"decided_after_note":false}'
check 'an approval before the note does not approve it' '.issues[] | select(.number == 307) | .design_note.approved_after_note' 'false'
check 'open questions with nothing after them are open' '[.issues[] | select(.open_questions) | .number]' '[304]'
check 'a decision after open questions answers them' '.issues[] | select(.number == 310) | .open_questions' 'false'
check 'an issue without a note has none' '.issues[] | select(.number == 304) | .design_note' 'null'
check 'two state labels are flagged' '[.issues[] | select(.multiple_state_labels) | .number]' '[304]'
check 'an objection with nothing after it is open' '[.issues[] | select(.open_objection) | .number]' '[305]'
check 'a long body is cut' '.issues[] | select(.number == 305) | [(.body | length), (.body | endswith(" [truncated]"))]' '[1512,true]'
check 'an idea carries its body' '.issues[] | select(.number == 306) | .body' '"Later."'
check 'release labels rank by version, the earliest of an issue counting' \
  '[.issues[] | select(.release_rank) | {(.number | tostring): .release_rank}] | add' \
  '{"301":1,"302":4,"303":3,"304":2,"305":5,"307":1}'
check 'each issue carries its state labels' '[.issues[] | select(.number == 304 or .number == 306) | .state]' '[["needs-triage","needs-design"],[]]'
check 'an issue with no state label carries its body' '.issues[] | select(.number == 309) | .body' '"No state yet."'
check 'a decision after an objection closes it' '.issues[] | select(.number == 309) | .open_objection' 'false'

rm "$work/milestones.json"
work_dir="$work" PATH="$work/bin:$PATH" "$script" --raw >/dev/null 2>&1; status=$?
if [ "$status" -ne 0 ]; then pass 'a failing gh fails the script'; else fail 'a failing gh fails the script' 'non-zero' "$status"; fi


# The report: one fixture, read by the script through the same gh stub.
report="$work/report"
mkdir -p "$report"

# mk <json>: an issue from n, labels, milestone, deps, parent, children, title, body, comments
mk() {
  jq -n --argjson spec "$1" --arg ready "$ready_body" '$spec as $s | {
    number: $s.n, title: ($s.title // "Issue \($s.n)"), body: ($s.body // $ready),
    author: {login: ($s.author // "mira")},
    labels: {nodes: [($s.labels // "") | split(",")[] | select(. != "") | {name: .}]},
    milestone: (if $s.milestone then {title: $s.milestone} else null end),
    assignees: {nodes: []},
    issueDependenciesSummary: {blockedBy: ($s.deps // [0,0])[0], blocking: ($s.deps // [0,0])[1]},
    parent: (if $s.parent then {number: $s.parent} else null end),
    subIssues: {nodes: [($s.children // [])[] | {number: ., state: "OPEN"}]},
    comments: {nodes: ($s.comments // [])}
  }'
}

{
  mk '{"n": 501, "labels": "ready-for-agent,alpha", "milestone": "Epic A"}'
  mk '{"n": 502, "labels": "ready-for-agent,alpha", "milestone": "Epic A", "deps": [0,2], "title": "Issue 502 | piped"}'
  mk '{"n": 503, "labels": "ready-for-agent,alpha", "milestone": "Epic A", "deps": [1,0]}'
  mk '{"n": 510, "labels": "ready-for-agent,alpha", "milestone": "Epic B"}'
  mk '{"n": 511, "labels": "ready-for-agent,alpha"}'
  mk '{"n": 512, "labels": "ready-for-agent,v1.0"}'
  mk '{"n": 520, "labels": "needs-design,alpha", "milestone": "Epic A", "body": "Design it."}'
  mk "{\"n\": 521, \"labels\": \"needs-design,alpha\", \"body\": \"Revise it.\", \"comments\": $note_then_decision}"
  mk '{"n": 522, "labels": "needs-design,alpha", "deps": [1,0], "body": "Later."}'
  mk '{"n": 530, "labels": "needs-triage,alpha", "milestone": "Epic A", "children": [531], "body": "Parent."}'
  mk '{"n": 531, "labels": "ready-for-agent,alpha", "milestone": "Epic A", "parent": 530}'
  mk '{"n": 540, "labels": "needs-triage,alpha", "body": "Grill it."}'
  mk "{\"n\": 541, \"labels\": \"needs-design,alpha\", \"body\": \"Asked.\", \"comments\": $open_questions}"
  mk '{"n": 550, "labels": "enhancement,alpha", "body": "Unlabelled.", "author": "github-actions"}'
  mk '{"n": 551, "labels": "idea", "body": "Some day."}'
  mk '{"n": 552, "labels": "ready-for-agent"}'
  mk '{"n": 553, "labels": "needs-triage", "body": "Grill it too."}'
  mk '{"n": 560, "labels": "ready-for-agent,high-priority"}'
  mk '{"n": 561, "labels": "ready-for-agent,alpha,high-priority"}'
  mk '{"n": 562, "labels": "ready-for-human,high-priority", "body": "By hand."}'
  mk '{"n": 563, "labels": "needs-triage,high-priority", "children": [564], "body": "Alarm parent."}'
  mk '{"n": 564, "labels": "needs-triage", "parent": 563, "children": [565], "body": "Middle."}'
  mk '{"n": 565, "labels": "ready-for-agent", "parent": 564}'
  mk '{"n": 570, "labels": "ready-for-agent,beta", "body": "Wanted."}'
  mk '{"n": 580, "labels": "ready-for-agent,alpha"}'
  mk '{"n": 590, "labels": "wayfinder:map,alpha", "body": "A map."}'
  mk '{"n": 591, "title": "Dependency Dashboard", "body": "Updates.", "author": "anichron-renovate"}'
  mk '{"n": 593, "title": "Dependency Dashboard", "body": "By hand."}'
  mk '{"n": 592, "title": "Action Required: Fix Renovate Configuration", "body": "Broken.", "author": "anichron-renovate"}'
} | page >"$report/page1.json"
: | page >"$report/page2.json"
echo '[
  {"title": "Epic A", "description": "Order: #501 → #999 (done) → #520 → #502 (#503 later) → #530. See #issuecomment-1.", "number": 1},
  {"title": "Epic B", "description": "Order: #510 → #501 (in Epic A)", "number": 2}
]' >"$report/milestones.json"
echo '[
  {"number": 601, "title": "feat: on it (#561)", "headRefName": "x", "closingIssuesReferences": []},
  {"number": 602, "title": "feat: also on it", "headRefName": "580-y", "closingIssuesReferences": []}
]' >"$report/prs.json"

run() { work_dir="$report" PATH="$work/bin:$PATH" "$script" "$@" 2>&1; }

# section <heading-prefix> <text>: the lines from that heading up to the next heading or Also noted
section() { awk -v h="$1" 'index($0, h) == 1 { on = 1; next } on && (/^## / || /^\*\*Also noted/) { exit } on' <<<"$2"; }
# rows <text>: the issue numbers of its table rows, in order
rows() { grep -oE '^\| #[0-9]+' <<<"$1" | tr -d '| #' | paste -sd, -; }

expect() {
  local label="$1" want="$2" got="$3"
  if [ "$got" = "$want" ]; then pass "$label"; else fail "$label" "$want" "$got"; fi
}
expect_line() {
  local label="$1" line="$2" text="$3"
  if grep -qF -- "$line" <<<"$text"; then pass "$label"; else fail "$label" "a line with: $line" "$text"; fi
}
expect_no_line() {
  local label="$1" line="$2" text="$3"
  if grep -qF -- "$line" <<<"$text"; then fail "$label" "no line with: $line" "$text"; else pass "$label"; fi
}

echo 'next-work.sh (the report)'

full=$(run); status=$?
expect 'the report exits 0' 0 "$status"
expect 'high priority comes first, no release before a release; a parent by its leaf children; skipped labels left out' \
  '560,565,561' "$(rows "$(section '## High priority' "$full")")"
expect_line 'high priority in progress says so, with its evidence' '| #561 | Issue 561 | alpha, high-priority | in progress: PR #601 |' "$full"
expect 'ready ranks by release, order index in its own milestone, blocking, then number' \
  '501,510,502,511,531,512' "$(rows "$(section '## Ready to implement' "$full")")"
expect_line 'a ready row names its milestone order, blocking and labels without the state' \
  '| #502 | Issue 502 \| piped | alpha | ready; Epic A, order 3; blocks 2 |' "$full"
expect_line 'a child names its parent' '| #531 | Issue 531 | alpha | ready; Epic A, not in its order; child of #530 |' "$full"
expect_line 'an issue without a milestone says so' '| #511 | Issue 511 | alpha | ready; no milestone |' "$full"
expect 'design lists needs-design without an approved note' '520,521' "$(rows "$(section '## Needs a design' "$full")")"
expect_line 'a design row says what the note needs' '| #521 | Issue 521 | alpha | note awaits revision to its decision; no milestone |' "$full"
expect_line 'a design row without a note says so' '| #520 | Issue 520 | alpha | needs-design, no note; Epic A, order 2 |' "$full"
expect 'grilling lists needs-triage and open questions' '540,541' "$(rows "$(section '## Needs grilling' "$full")")"
expect_line 'a grilling row names its reason' '| #541 | Issue 541 | alpha | open questions unanswered; no milestone |' "$full"
expect 'no release label lists ready, then grilling' '552,553' "$(rows "$(section '## No release label' "$full")")"
expect_line 'a no-release row names its state' '| #553 | Issue 553 | Grilling |  | needs-triage; no milestone |' "$full"
expect 'ideas list ideas' '551' "$(rows "$(section '## Ideas' "$full")")"
expect_line 'a table says how many it holds' '6 issues.' "$(section '## Ready to implement' "$full")"
notes=$(sed -n '/^\*\*Also noted/,$p' <<<"$full")
expect 'also noted lists what nothing else lists' '503,522,550,570,592,593' "$(grep -oE '^- #[0-9]+' <<<"$notes" | tr -d '# -' | paste -sd, -)"
expect_line 'a blocked ready issue is noted' '- #503 Issue 503: blocked by 1' "$notes"
expect_line 'a blocked design candidate is noted' '- #522 Issue 522: blocked by 1, needs a design' "$notes"
expect_line 'an issue with no state label is noted, a bot opening it or not' '- #550 Issue 550: no state label' "$notes"
expect_line 'a Dependency Dashboard someone else opens is noted' '- #593 Dependency Dashboard: no state label' "$notes"
expect_line 'another issue Renovate opens is noted' '- #592 Action Required: Fix Renovate Configuration: no state label' "$notes"
expect_line 'a ready issue failing readiness is noted' '- #570 Issue 570: fails readiness' "$notes"
expect_no_line 'an idea has no state label and is not noted' '#551 Issue 551: no state label' "$notes"
expect_no_line 'a parent is not listed itself' '| #530 ' "$full"
expect_no_line 'an issue in progress is not listed' '#580' "$full"
expect_no_line 'a wayfinder issue is not listed' '#590' "$full"
expect_no_line "Renovate's Dependency Dashboard is not listed" '#591' "$full"

filtered=$(run --release v1.0 --table ready)
expect 'filters keep high priority' '560,565,561' "$(rows "$(section '## High priority' "$filtered")")"
expect 'a release filter narrows the table' '512' "$(rows "$(section '## Ready to implement' "$filtered")")"
expect_no_line 'a table filter leaves the other tables out' '## Needs a design' "$filtered"
expect_line 'a release filter narrows also noted' '**Also noted:** none.' "$filtered"
released=$(run --release v1.0)
expect_no_line 'an empty no-release table is left out' '## No release label' "$released"
expect_no_line 'an empty ideas table is left out' '## Ideas' "$released"
expect_line 'an empty table named by --table says so' 'None.' "$(section '## Ideas' "$(run --release v1.0 --table ideas)")"

by_milestone=$(run --milestone 'Epic B' --table ready --table grilling)
expect 'a milestone filter narrows the table' '510' "$(rows "$(section '## Ready to implement' "$by_milestone")")"
expect_line 'an empty table says so' 'None.' "$(section '## Needs grilling' "$by_milestone")"

run --bogus >/dev/null; status=$?
expect 'an unknown option exits 2' 2 "$status"
run --table nope >/dev/null; status=$?
expect 'an unknown table exits 2' 2 "$status"

echo
if [ "$failures" -eq 0 ]; then echo 'all passed'; else echo "$failures failed"; exit 1; fi
