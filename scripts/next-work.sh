#!/usr/bin/env bash
# Usage: scripts/next-work.sh [--release <label>]... [--milestone <title>]...
#                             [--table <name>]... | --raw
#
# Prints the /next-work report as markdown: the open issues, classified and
# ranked, in the tables .claude/skills/next-work/SKILL.md shows.
#
# High priority: every open `high-priority` issue, whatever the filters, ranked
# as below but without a release first. A parent is listed by its open
# children, an issue in progress says so with its evidence, and none of them is
# listed again below.
#
# Renovate's Dependency Dashboard (titled `Dependency Dashboard`, its author's
# login naming Renovate) is left out before anything else, --raw included;
# every other issue, a bot's included, is classified as below.
#
# Classification, the first rule that matches:
#   skip      ready-for-human, needs-info, wontfix or `wayfinder:*`; in
#             progress (below)
#   idea      labelled `idea`: the Ideas table, the 5 lowest-numbered
#   parent    has open sub-issues: not listed, its children are
#   grilling  open questions, an open objection, or `needs-triage`
#   noted     no state label; more than one state label
#   design    `needs-design` without an approved latest note (blocked: noted)
#   ready     `ready-for-agent` passing readiness and not blocked (else noted)
# An issue with a release label goes to its table (Ready, Design, Grilling; at
# most 10 rows each, "None." when empty), one without to the No release label
# table. No release label and Ideas are left out when empty, unless named by
# --table.
#
# Rank: release, earliest first and none last; the order index, where the issue
# first appears among the open issues its own milestone's description names,
# none last; more issues blocked first; lower number first.
#
# --release and --milestone keep only issues with that label or milestone, in
# every table and in Also noted. --table names the tables printed: ready,
# design, grilling, no-release, ideas, noted (only Also noted). Also noted is
# always printed. Each filter may repeat; values of one filter are alternatives.
#
# --raw prints instead the JSON the report is built from: the open milestones
# with their descriptions, and every open issue with its labels, state labels,
# milestone, dependency counts, parent and open sub-issues, what shows it is in
# progress, and the facts otherwise read comment by comment.
#
# `in_progress` lists an open PR that closes the issue or names it (a title
# ending `(#n)` or `(#n, #m)`, or a head branch `n-…`, `n-m-…` or `…/n-…`), a
# worktree of this repository on this machine on such a branch, and each
# assignee. Empty means nobody is on it.
#
# `release_rank` places the issue's earliest release label (named as
# docs/agents/triage-labels.md, "Release labels", says) among those on open
# issues (1 = first), or is null without one.
#
# A ready-for-agent issue carries `readiness_ok` (scripts/issue-readiness.sh)
# and no body. Every other issue carries its body, cut at 1500 characters,
# whether an approval or a decision came after its latest design note, and
# whether an objection or open questions are still open. The state labels are
# scripts/state-labels.sh's.
#
# Exit 0: printed. Exit 1: gh, git or jq failed. Exit 2: usage.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

usage() { echo "$1" >&2; echo 'usage: scripts/next-work.sh [--release <label>]... [--milestone <title>]... [--table <name>]... | --raw' >&2; exit 2; }

raw=false
releases='[]'
milestone_filter='[]'
tables='[]'
while [ "$#" -gt 0 ]; do
  case "$1" in
    --raw) raw=true; shift ;;
    --release|--milestone|--table)
      [ "$#" -ge 2 ] || usage "$1 needs a value"
      case "$1" in
        --release) releases=$(jq -c --arg v "$2" '. + [$v]' <<<"$releases") ;;
        --milestone) milestone_filter=$(jq -c --arg v "$2" '. + [$v]' <<<"$milestone_filter") ;;
        --table)
          case "$2" in
            ready|design|grilling|no-release|ideas|noted) tables=$(jq -c --arg v "$2" '. + [$v]' <<<"$tables") ;;
            *) usage "unknown table: $2" ;;
          esac ;;
      esac
      shift 2 ;;
    -h|--help) sed -n '2,/^set -euo/p' "$0" | sed '$d; s/^# \{0,1\}//'; exit 0 ;;
    *) usage "unknown option: $1" ;;
  esac
done

states=$("$here/state-labels.sh" | jq -R . | jq -s .)

query='query($owner: String!, $repo: String!, $endCursor: String) {
  repository(owner: $owner, name: $repo) {
    issues(states: OPEN, first: 50, after: $endCursor) {
      pageInfo { hasNextPage endCursor }
      nodes {
        number title body
        author { login }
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

issues=$(jq -s '[.[].data.repository.issues.nodes[] | select((.author.login // "" | test("renovate"; "i")) and .title == "Dependency Dashboard" | not)]' <<<"$pages")

readiness='[]'
while IFS= read -r issue; do
  [ -n "$issue" ] || continue
  number=$(jq -r '.number' <<<"$issue")
  if "$here/issue-readiness.sh" <<<"$issue" >/dev/null; then ok=true; else ok=false; fi
  readiness=$(jq -c --argjson n "$number" --argjson ok "$ok" '. + [{number: $n, ok: $ok}]' <<<"$readiness")
done < <(jq -c '.[]
  | select(any(.labels.nodes[]; .name == "ready-for-agent"))
  | {number, body, labels: .labels.nodes, comments: [.comments.nodes[] | {body}]}' <<<"$issues")

data=$(jq -cn --argjson issues "$issues" --argjson milestones "$milestones" --argjson readiness "$readiness" --argjson states "$states" \
  --argjson prs "$prs" --argjson worktrees "$worktrees" '
  def branch_issues: [scan("(?:^|/)((?:[0-9]+-)+)") | .[0] | split("-")[] | select(. != "") | tonumber];
  def heading($name): test("(?m)^##[[:space:]]+" + $name + "\\b");
  def approval: test("^[[:space:]*]*Design approved"; "i");
  def answered($comments; $after; answer): any($comments[]; .createdAt > $after.createdAt and (.body | answer));
  def release_key:
    {alpha: [1, 0, 0], beta: [1, 0, 1], rc: [1, 0, 2]}[.]
    // if test("^v[0-9]+\\.[0-9]+$") then .[1:] | split(".") | map(tonumber) + [3] else null end;

  ($readiness | map({key: (.number | tostring), value: .ok}) | from_entries) as $ok
  | ([$prs[] | {evidence: "PR #\(.number)", issues: ([.closingIssuesReferences[].number]
      + [.title | capture("\\((?<g>#[0-9]+(?:, #[0-9]+)*)\\)$").g | scan("[0-9]+") | tonumber] + (.headRefName | branch_issues))}]
    + [$worktrees[] | {evidence: "worktree \(.)", issues: branch_issues}]) as $work
  | ([$issues[].labels.nodes[].name | release_key | select(. != null)] | unique) as $releases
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
            release_rank: (([$labels[] | release_key | select(. != null)] | min) as $key
              | if $key == null then null else ($releases | index([$key])) + 1 end),
            milestone: .milestone.title,
            blocked_by: .issueDependenciesSummary.blockedBy,
            blocking: .issueDependenciesSummary.blocking,
            in_progress: (.number as $n | ([$work[] | select(.issues | index($n)) | .evidence] | unique)
              + [.assignees.nodes[] | "assignee \(.login)"]),
            parent: .parent.number,
            open_children: [.subIssues.nodes[] | select(.state == "OPEN") | .number],
            state: $state,
            multiple_state_labels: ($state | length > 1)
          }
        + if $labels | index("ready-for-agent") then {readiness_ok: $ok[.number | tostring]}
          else
            {
              body: (if (.body | length) > 1500 then .body[:1500] + " [truncated]" else .body end),
              design_note: (if $note == null then null else {
                approved_after_note: answered($comments; $note; approval),
                decided_after_note: answered($comments; $note; heading("Decision"))
              } end),
              open_objection: ($objection != null and (answered($comments; $objection; approval or heading("Decision")) | not)),
              open_questions: ($questions != null and (answered($comments; $questions; heading("Decision")) | not))
            }
          end
      ]
    }')

if $raw; then
  printf '%s\n' "$data"
  exit 0
fi

jq -r --argjson releases "$releases" --argjson milestone_filter "$milestone_filter" --argjson tables "$tables" '
  def has_label($l): .labels | index($l) != null;
  def cell: tostring | gsub("\\|"; "\\|");
  def uniq_in_order: reduce .[] as $x ([]; if index([$x]) then . else . + [$x] end);
  def last_rank: 1000000000;

  ([.issues[].number]) as $open
  | ([.milestones[] | {key: .title, value: ([.description | scan("#([0-9]+)") | .[0] | tonumber
      | select(. as $n | $open | index($n))] | uniq_in_order)}] | from_entries) as $order
  | (.issues | map(. + {order: (.number as $n | ($order[.milestone // ""] // []) | index($n) | if . == null then null else . + 1 end)})) as $issues
  | ($issues | map({key: (.number | tostring), value: .}) | from_entries) as $by_number

  | def classify:
      .blocked_by as $blocked
      | if any(.labels[]; IN("ready-for-human", "needs-info", "wontfix") or startswith("wayfinder:")) then null
      elif .in_progress != [] then {kind: "progress", reason: "in progress: \(.in_progress | join(", "))"}
      elif has_label("idea") then {kind: "idea", reason: "idea"}
      elif .open_children != [] then {kind: "parent"}
      elif .open_questions then {kind: "grilling", reason: "open questions unanswered"}
      elif .open_objection then {kind: "grilling", reason: "open objection"}
      elif (.state | index("needs-triage")) then {kind: "grilling", reason: "needs-triage"}
      elif .state == [] then {kind: "noted", reason: "no state label"}
      elif .multiple_state_labels then {kind: "noted", reason: "state labels \(.state | join(", "))"}
      elif has_label("needs-design") then
        (if .design_note == null then {kind: "design", reason: "needs-design, no note"}
         elif .design_note.approved_after_note then {kind: "noted", reason: "note approved, still needs-design"}
         elif .design_note.decided_after_note then {kind: "design", reason: "note awaits revision to its decision"}
         else {kind: "design", reason: "note awaits review"} end)
        | if .kind == "design" and $blocked > 0 then {kind: "noted", reason: "blocked by \($blocked), needs a design"} else . end
      elif has_label("ready-for-agent") then
        (if .readiness_ok | not then {kind: "noted", reason: "fails readiness"}
         elif .blocked_by > 0 then {kind: "noted", reason: "blocked by \(.blocked_by)"}
         else {kind: "ready", reason: "ready"} end)
      else null end;
    def classified: . as $i | classify as $c | if $c == null then empty else $i + $c end;
    def evidence:
      [.reason]
      + [if .milestone == null then "no milestone"
         elif .order == null then "\(.milestone), not in its order"
         else "\(.milestone), order \(.order)" end]
      + (if .blocking > 0 then ["blocks \(.blocking)"] else [] end)
      + (if .parent != null then ["child of #\(.parent)"] else [] end)
      | join("; ");
    def rank($none_first): sort_by([
      (if .release_rank == null then (if $none_first then 0 else last_rank end) else .release_rank end),
      (.order // last_rank), -.blocking, .number]);
    def shown_labels: . as $i | [.labels[] | select(. as $l | $i.state | index($l) | not)] | join(", ");
    def kind_name: {ready: "Ready", design: "Design", grilling: "Grilling"}[.kind];
    def row: "| #\(.number) | \(.title | cell) | \(shown_labels | cell) | \(evidence | cell) |";
    def table($heading; $header; rows_of; $limit):
      if length == 0 then "\($heading)\n\nNone.\n"
      else "\($heading)\n\n\($header)\n\($header | gsub("[^|]"; "-"))\n"
        + (.[:$limit] | map(rows_of) | join("\n"))
        + "\n\n" + (if length > $limit then "\($limit) of \(length) shown.\n" else "\(length) issue\(if length == 1 then "" else "s" end).\n" end)
      end;
    def wanted($t): ($tables == []) or ($tables | index($t) != null);
    def filtered:
      select(($releases == []) or any(.labels[]; . as $l | $releases | index($l)))
      | select(($milestone_filter == []) or (.milestone as $m | $milestone_filter | index($m)));

    ([$issues[] | select(has_label("high-priority")) | classified
      | def leaves: if .kind == "parent" then .open_children[] | $by_number[tostring] | classified | leaves else . end;
        leaves]
      | unique_by(.number) | rank(true)) as $urgent
    | ([$urgent[].number]) as $taken
    | ([$issues[] | select(.number as $n | $taken | index($n) | not) | classified | filtered]) as $rest
    | ($rest | map(select(.release_rank != null))) as $released
    | [
        (if $urgent == [] then empty else
          ($urgent | table("## High priority"; "| # | Title | Labels | Why |";
            if .kind == "progress" then "| #\(.number) | \(.title | cell) | \(shown_labels | cell) | \(.reason | cell) |"
            elif .kind == "noted" then "| #\(.number) | \(.title | cell) | \(shown_labels | cell) | \("also noted: " + .reason | cell) |"
            else row end; 1000)) end),
        (if wanted("ready") then $released | map(select(.kind == "ready")) | rank(false)
          | table("## Ready to implement"; "| # | Title | Labels | Why |"; row; 10) else empty end),
        (if wanted("design") then $released | map(select(.kind == "design")) | rank(false)
          | table("## Needs a design (`/design-issue <n>`)"; "| # | Title | Labels | Why |"; row; 10) else empty end),
        (if wanted("grilling") then $released | map(select(.kind == "grilling")) | rank(false)
          | table("## Needs grilling with the maintainer"; "| # | Title | Labels | Why |"; row; 10) else empty end),
        (if wanted("no-release") then [("ready", "design", "grilling") as $k
            | $rest | map(select(.release_rank == null and .kind == $k)) | rank(false)[]]
          | table("## No release label"; "| # | Title | State | Labels | Why |";
              "| #\(.number) | \(.title | cell) | \(kind_name) | \(shown_labels | cell) | \(evidence | cell) |"; 1000)
          | select($tables != [] or (endswith("None.\n") | not)) else empty end),
        (if wanted("ideas") then $rest | map(select(.kind == "idea")) | sort_by(.number)
          | table("## Ideas"; "| # | Title | Labels |";
              "| #\(.number) | \(.title | cell) | \(shown_labels | cell) |"; 5)
          | select($tables != [] or (endswith("None.\n") | not)) else empty end),
        ($rest | map(select(.kind == "noted")) | rank(false)
          | if length == 0 then "**Also noted:** none."
            else "**Also noted:**\n\n" + (map("- #\(.number) \(.title): \(.reason)") | join("\n")) end)
      ]
    | join("\n")
' <<<"$data"
