#!/usr/bin/env bash
# Usage: scripts/next-work.sh
#
# Prints, as one JSON object, what the /next-work skill classifies: the open
# milestones with their descriptions, and every open issue with its labels,
# milestone, dependency counts, parent and open sub-issues, what shows it is
# in progress, and the facts the skill would otherwise read comment by comment.
#
# `in_progress` lists an open PR that closes the issue or names it (a title
# ending `(#n)` or `(#n, #m)`, or a head branch `n-…`, `n-m-…` or `…/n-…`), a
# worktree of this repository on this machine on such a branch, and each
# assignee. Empty means nobody is on it.
#
# A ready-for-agent issue carries `readiness_ok` (scripts/issue-readiness.sh)
# and no body. Every other issue not labelled deferred carries its body, cut at
# 1500 characters, whether an approval or a decision came after its latest
# design note, and whether an objection or open questions are still open. The
# state labels are those of docs/agents/triage-labels.md.
#
# Exit 0: printed. Exit 1: gh, git or jq failed.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
labels_doc="$here/../docs/agents/triage-labels.md"

states=$(awk -F'|' '
  function label(cell) { return cell ~ /^ *`[^` ]+` *$/ }
  /^\|/ {
    cell = label($3) ? $3 : label($2) ? $2 : ""
    gsub(/[ `]/, "", cell)
    if (cell != "") print cell
  }' "$labels_doc" | jq -R . | jq -s .)
[ "$(jq length <<<"$states")" -gt 0 ] || { echo "no state labels in $labels_doc" >&2; exit 1; }

query='query($owner: String!, $repo: String!, $endCursor: String) {
  repository(owner: $owner, name: $repo) {
    issues(states: OPEN, first: 50, after: $endCursor) {
      pageInfo { hasNextPage endCursor }
      nodes {
        number title body
        labels(first: 30) { nodes { name } }
        milestone { title }
        assignees(first: 10) { nodes { login } }
        issueDependenciesSummary { blockedBy blocking }
        parent { number }
        subIssues(first: 50) { nodes { number state } }
        comments(last: 100) { nodes { body createdAt } }
      }
    }
  }
}'

pages=$(gh api graphql --paginate -F owner='{owner}' -F repo='{repo}' -f query="$query")
milestones=$(gh api --paginate 'repos/{owner}/{repo}/milestones?state=open&per_page=100' | jq -s 'add // []')
prs=$(gh pr list --state open --limit 200 --json number,title,headRefName,closingIssuesReferences)
worktrees=$(git -C "$here" worktree list --porcelain | sed -n 's|^branch refs/heads/||p' | jq -R . | jq -s .)

issues=$(jq -s '[.[].data.repository.issues.nodes[]]' <<<"$pages")

ready='[]'
while IFS= read -r issue; do
  [ -n "$issue" ] || continue
  number=$(jq -r '.number' <<<"$issue")
  if "$here/issue-readiness.sh" <<<"$issue" >/dev/null; then ok=true; else ok=false; fi
  ready=$(jq -c --argjson n "$number" --argjson ok "$ok" '. + [{number: $n, ok: $ok}]' <<<"$ready")
done < <(jq -c '.[]
  | select(any(.labels.nodes[]; .name == "ready-for-agent"))
  | {number, body, labels: .labels.nodes, comments: [.comments.nodes[] | {body}]}' <<<"$issues")

jq -cn --argjson issues "$issues" --argjson milestones "$milestones" --argjson ready "$ready" --argjson states "$states" \
  --argjson prs "$prs" --argjson worktrees "$worktrees" '
  def branch_issues: [scan("(?:^|/)((?:[0-9]+-)+)") | .[0] | split("-")[] | select(. != "") | tonumber];
  def heading($name): test("(?m)^##[[:space:]]+" + $name + "\\b");
  def approval: test("^[[:space:]*]*Design approved"; "i");
  def answered($comments; $after; answer): any($comments[]; .createdAt > $after.createdAt and (.body | answer));

  ($ready | map({key: (.number | tostring), value: .ok}) | from_entries) as $ok
  | ([$prs[] | {evidence: "PR #\(.number)", issues: ([.closingIssuesReferences[].number]
      + [.title | capture("\\((?<g>#[0-9]+(?:, #[0-9]+)*)\\)$").g | scan("[0-9]+") | tonumber] + (.headRefName | branch_issues))}]
    + [$worktrees[] | {evidence: "worktree \(.)", issues: branch_issues}]) as $work
  | {
      milestones: [$milestones[] | {title, description}],
      issues: [$issues[]
        | ([.labels.nodes[].name]) as $labels
        | ([$labels[] | select(. as $l | $states | index($l))]) as $state
        | (.comments.nodes) as $comments
        | ([$comments[] | select(.body | heading("Design note"))] | last) as $note
        | ([$comments[] | select(.body | heading("Objection"))] | last) as $objection
        | ([$comments[] | select(.body | heading("Open questions"))] | last) as $questions
        | {
            number, title,
            labels: $labels,
            milestone: .milestone.title,
            blocked_by: .issueDependenciesSummary.blockedBy,
            blocking: .issueDependenciesSummary.blocking,
            in_progress: (.number as $n | ([$work[] | select(.issues | index($n)) | .evidence] | unique)
              + [.assignees.nodes[] | "assignee \(.login)"]),
            parent: .parent.number,
            open_children: [.subIssues.nodes[] | select(.state == "OPEN") | .number],
            multiple_state_labels: ($state | length > 1)
          }
        + if $labels | index("ready-for-agent") then {readiness_ok: $ok[.number | tostring]}
          elif $labels | index("deferred") | not then
            {
              body: (if (.body | length) > 1500 then .body[:1500] + " [truncated]" else .body end),
              design_note: (if $note == null then null else {
                approved_after_note: answered($comments; $note; approval),
                decided_after_note: answered($comments; $note; heading("Decision"))
              } end),
              open_objection: ($objection != null and (answered($comments; $objection; approval or heading("Decision")) | not)),
              open_questions: ($questions != null and (answered($comments; $questions; heading("Decision")) | not))
            }
          else {} end
      ]
    }'
