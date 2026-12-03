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
  *'worktree list --porcelain') cat "$work_dir/worktrees.txt" ;;
  *'ls-remote --heads origin') cat "$work_dir/branches.txt" ;;
  *) exit 1 ;;
esac
EOF
chmod +x "$work/bin/gh" "$work/bin/git"

issue() {
  jq -n --argjson n "$1" --arg labels "$2" --arg body "$3" --argjson comments "${4:-[]}" --argjson deps "${5:-[0,0]}" '{
    number: $n, title: "Issue \($n)", body: $body,
    labels: {nodes: [$labels | split(",")[] | select(. != "") | {name: .}]},
    milestone: {title: "Epic 6: Admin UI"},
    assignees: {nodes: []},
    issueDependenciesSummary: {blockedBy: $deps[0], blocking: $deps[1]},
    closedByPullRequestsReferences: {nodes: (if $n == 301 then [{number: 401}] elif $n == 303 then [{number: 406}] else [] end)},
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
  issue 301 'ready-for-agent,v1.0' "$ready_body"
  issue 302 'needs-design' 'Needs a note.' "$note_then_decision"
} | page >"$work/page1.json"
{
  issue 303 'needs-design' 'Revised.' "$two_notes"
  issue 304 'needs-triage,needs-design' 'Both.' "$open_questions"
  issue 305 'needs-triage' "$long_body" "$objection"
  issue 306 'needs-triage,deferred' 'Later.'
  issue 307 'needs-design' 'Next line.' "$approval_before_note"
  issue 308 'ready-for-human' 'By hand.'
  issue 309 'enhancement' 'No state yet.' "$answered_objection"
  issue 310 'needs-triage' 'Answered.' "$answered_questions"
} | page >"$work/page2.json"
echo '[{"title": "Epic 6: Admin UI", "description": "Order: #301 → #302", "number": 6}]' >"$work/milestones.json"
cat >"$work/prs.json" <<'EOF'
[
  {"number": 401, "title": "feat: Closes it (#301)", "headRefName": "301-closes"},
  {"number": 402, "title": "feat: Draft without a closing keyword (#302)", "headRefName": "draft"},
  {"number": 403, "title": "refactor: After #303's plan (#999)", "headRefName": "999-after"},
  {"number": 404, "title": "chore: Branch only", "headRefName": "fix/304-thing"},
  {"number": 405, "title": "chore(deps): Bump", "headRefName": "dependabot/npm-305f418739"},
  {"number": 406, "title": "fix: Named nowhere", "headRefName": "unnamed"}
]
EOF
cat >"$work/worktrees.txt" <<'EOF'
worktree /repo
HEAD 0000000000000000000000000000000000000000
branch refs/heads/master

worktree /repo/.claude/worktrees/307-x
HEAD 0000000000000000000000000000000000000000
branch refs/heads/fix/307-x

worktree /repo/.claude/worktrees/1308-y
HEAD 0000000000000000000000000000000000000000
branch refs/heads/1308-y

worktree /repo/.claude/worktrees/309-detached
HEAD 0000000000000000000000000000000000000000
detached
EOF
cat >"$work/branches.txt" <<'EOF'
0000000000000000000000000000000000000000	refs/heads/master
0000000000000000000000000000000000000000	refs/heads/fix/304-thing
0000000000000000000000000000000000000000	refs/heads/fix/307-x
0000000000000000000000000000000000000000	refs/heads/310-pushed
EOF

out=$(work_dir="$work" PATH="$work/bin:$PATH" "$script" 2>&1); status=$?

check() {
  local label="$1" filter="$2" want="$3" got
  got=$(jq -c "$filter" <<<"$out" 2>&1)
  if [ "$got" = "$want" ]; then pass "$label"; else fail "$label" "$want" "$got"; fi
}

echo 'next-work.sh'

if [ "$status" -eq 0 ]; then pass 'exits 0'; else fail 'exits 0' 0 "$status: $out"; fi
check 'issues from every page are listed' '[.issues[].number]' '[300,301,302,303,304,305,306,307,308,309,310]'
check 'a PR that closes the issue and names it in its title is listed once' '.issues[] | select(.number == 301) | .in_progress' '["PR #401"]'
check 'a PR that only closes the issue is in progress' '.issues[] | select(.number == 303) | .in_progress' '["PR #406"]'
check 'a PR whose title ends with the issue is in progress' '.issues[] | select(.number == 302) | .in_progress' '["PR #402"]'
check 'a PR whose branch names the issue is in progress' '.issues[] | select(.number == 304) | .in_progress' '["PR #404"]'
check 'a worktree whose branch names the issue is in progress' '.issues[] | select(.number == 307) | .in_progress' '["worktree fix/307-x"]'
check 'a detached worktree whose folder names the issue is in progress' '.issues[] | select(.number == 309) | .in_progress' '["worktree 309-detached"]'
check 'a pushed branch is evidence only when no PR or worktree covers it' '.issues[] | select(.number == 310) | .in_progress' '["branch 310-pushed"]'
check 'a passing mention, a longer number or a hash is no evidence' '[.issues[] | select(.in_progress != []) | .number]' '[301,302,303,304,307,309,310]'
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
check 'a deferred issue carries no body' '.issues[] | select(.number == 306) | has("body")' 'false'
check 'an issue with no state label carries its body' '.issues[] | select(.number == 309) | .body' '"No state yet."'
check 'a decision after an objection closes it' '.issues[] | select(.number == 309) | .open_objection' 'false'

rm "$work/milestones.json"
work_dir="$work" PATH="$work/bin:$PATH" "$script" >/dev/null 2>&1; status=$?
if [ "$status" -ne 0 ]; then pass 'a failing gh fails the script'; else fail 'a failing gh fails the script' 'non-zero' "$status"; fi

echo
if [ "$failures" -eq 0 ]; then echo 'all passed'; else echo "$failures failed"; exit 1; fi
