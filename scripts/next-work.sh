#!/usr/bin/env bash
# Usage: scripts/next-work.sh
#
# Prints, as one JSON object, what the /next-work skill classifies: the open
# milestones with their descriptions, and every open issue with its labels,
# milestone, dependency counts, parent and open sub-issues, whether an open PR
# closes it, and the facts the skill would otherwise read comment by comment.
#
# A ready-for-agent issue carries `readiness_ok` (scripts/issue-readiness.sh)
# and no body. Every other issue not labelled deferred carries its body, cut at
# 1500 characters, its latest design note's `decision_needed` and
# `hard_to_reverse`, whether an approval or a decision came after that note,
# and whether an objection is still open. The state labels are those of
# docs/agents/triage-labels.md.
#
# Exit 0: printed. Exit 1: gh or jq failed.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
labels_doc="$here/../docs/agents/triage-labels.md"

states=$(awk -F'|' '/^\|/ {
  a = $2; b = $3; gsub(/[ `]/, "", a); gsub(/[ `]/, "", b)
  if ($3 ~ /`/ && $2 ~ /`/) print b; else if ($2 ~ /`/) print a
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
        closedByPullRequestsReferences(first: 1, includeClosedPrs: false) { totalCount }
        parent { number }
        subIssues(first: 50) { nodes { number state } }
        comments(last: 100) { nodes { body createdAt } }
      }
    }
  }
}'

pages=$(gh api graphql --paginate -F owner='{owner}' -F repo='{repo}' -f query="$query")
milestones=$(gh api --paginate 'repos/{owner}/{repo}/milestones?state=open&per_page=100' | jq -s 'add // []')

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

jq -cn --argjson issues "$issues" --argjson milestones "$milestones" --argjson ready "$ready" --argjson states "$states" '
  def heading($name): test("(?m)^##[[:space:]]+" + $name + "\\b");
  def field($name):
    (split("\n")) as $lines
    | ([range(0; $lines | length)
        | select($lines[.] | test("^[[:space:]]*([-*][[:space:]]+)?\\*\\*" + $name + ":?\\*\\*:?"; "i"))] | first) as $i
    | if $i == null then null
      else ($lines[$i] | sub("^[[:space:]]*([-*][[:space:]]+)?\\*\\*" + $name + ":?\\*\\*:?[[:space:]]*"; ""; "i")) as $rest
        | if $rest != "" then $rest
          else [$lines[$i + 1:][] | select(test("[^[:space:]]"))] | first // ""
          end
      end;
  def settled: test("^[[:space:]]*(none|nothing|n/a)\\b"; "i");
  def approval: test("^[[:space:]*]*Design approved"; "i");

  ($ready | map({key: (.number | tostring), value: .ok}) | from_entries) as $ok
  | {
      milestones: [$milestones[] | {title, description}],
      issues: [$issues[]
        | ([.labels.nodes[].name]) as $labels
        | ([$labels[] | select(. as $l | $states | index($l))]) as $state
        | (.comments.nodes) as $comments
        | ([$comments[] | select(.body | heading("Design note"))] | last) as $note
        | ([$comments[] | select(.body | heading("Objection"))] | last) as $objection
        | {
            number, title,
            labels: $labels,
            milestone: .milestone.title,
            assignees: [.assignees.nodes[].login],
            blocked_by: .issueDependenciesSummary.blockedBy,
            blocking: .issueDependenciesSummary.blocking,
            has_open_pr: (.closedByPullRequestsReferences.totalCount > 0),
            parent: .parent.number,
            open_children: [.subIssues.nodes[] | select(.state == "OPEN") | .number],
            multiple_state_labels: ($state | length > 1)
          }
        + if $labels | index("ready-for-agent") then {readiness_ok: $ok[.number | tostring]}
          elif $labels | index("deferred") | not then
            {
              body: (if (.body | length) > 1500 then .body[:1500] + " [truncated]" else .body end),
              design_note: (if $note == null then null else {
                decision_needed: ($note.body | field("Decision needed") | if . == null or settled then null else . end),
                hard_to_reverse: ($note.body | field("Hard to reverse") | . != null and (settled | not)),
                approved_after_note: any($comments[]; .createdAt > $note.createdAt and (.body | approval)),
                decided_after_note: any($comments[]; .createdAt > $note.createdAt and (.body | heading("Decision")))
              } end),
              open_objection: ($objection != null and (any($comments[]; .createdAt > $objection.createdAt
                and ((.body | approval) or (.body | heading("Decision")))) | not))
            }
          else {} end
      ]
    }'
