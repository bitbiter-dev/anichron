#!/usr/bin/env bash
# Tests for issue-readiness.sh. Run: scripts/issue-readiness.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/issue-readiness.sh"

# issue <number> <labels-csv> <body> [comment ...]; opened by $author and the comments by $association, else the owner
issue() {
  local number="$1" labels="$2" body="$3"
  shift 3
  jq -n --argjson number "$number" --arg association "${association:-OWNER}" --arg author "${author:-o}" --arg labels "$labels" --arg body "$body" \
    '{number: $number, url: "https://github.com/o/r/issues/\($number)", author: {login: $author}, labels: ($labels | split(",") | map(select(. != "") | {name: .})), body: $body,
      comments: ($ARGS.positional | map({body: ., authorAssociation: $association}))}' --args "$@"
}

check() {
  local label="$1" want_status="$2" needle="$3" json="$4" out status
  out=$("$script" <<<"$json" 2>&1); status=$?
  if [ "$status" -ne "$want_status" ]; then
    fail "$label" "exit $want_status" "exit $status with: $out"
  elif [ -n "$needle" ] && [[ "$out" != *"$needle"* ]]; then
    fail "$label" "output containing '$needle'" "$out"
  elif [ -z "$needle" ] && [ -n "$out" ]; then
    fail "$label" 'no output' "$out"
  else
    pass "$label"
  fi
}

complete=$'## What to build\nA thing.\n\n## First caller\nThe On This Day endpoint (#38).\n\n## Design\nDesign: not needed because it reuses the existing repository pattern.'

echo 'issue-readiness.sh'
check 'a complete issue is ready and silent' 0 '' "$(issue 300 ready-for-agent "$complete")"
check 'a link to the design note counts' 0 '' \
  "$(issue 300 ready-for-agent $'## First caller\nCI.\n\n## Design\nhttps://github.com/o/r/issues/300#issuecomment-1')"
check 'a missing first caller is named' 1 'First caller' \
  "$(issue 300 ready-for-agent $'## What to build\nA thing.\n\n## Design\nDesign: not needed because it is docs only.')"
check 'an empty first caller section is missing' 1 'First caller' \
  "$(issue 300 ready-for-agent $'## First caller\n\n## Design\nDesign: not needed because it is docs only.')"
while IFS= read -r empty; do
  check "a first caller of only '$empty' is missing" 1 'First caller' \
    "$(issue 300 ready-for-agent $'**First caller:** '"$empty"$'\n\n## Design\nDesign: not needed because it is docs only.')"
  check "a first caller section of only '$empty' is missing" 1 'First caller' \
    "$(issue 300 ready-for-agent $'## First caller\n'"$empty"$'\n\n## Design\nDesign: not needed because it is docs only.')"
done <<'EMPTY'
-
<!-- fill in -->
EMPTY
check 'a first caller section of only a subheading is missing' 1 'First caller' \
  "$(issue 300 ready-for-agent $'## First caller\n### Who\n\n## Design\nDesign: not needed because it is docs only.')"
check 'a design reason inside a comment is missing' 1 'Design' \
  "$(issue 300 ready-for-agent $'## First caller\nCI.\n\n## Design\n<!-- not needed because of a reason -->')"
check 'a first caller below its field counts' 0 '' \
  "$(issue 300 ready-for-agent $'**First caller:**\nCI.\n\n**Design:** not needed because it is docs only.')"
check 'a section keeps its labelled paragraphs' 0 '' \
  "$(issue 300 ready-for-agent $'## First caller\n\n**Endpoint:** On This Day\n\n## Design\nDesign: not needed because it is docs only.')"
check 'an unclosed comment named in code hides nothing' 0 '' \
  "$(issue 300 ready-for-agent $'An open `<!--` breaks it.\n\n'"$complete")"
check 'a missing design part is named' 1 'Design' \
  "$(issue 300 ready-for-agent $'## First caller\nCI.')"
check '"not needed" without a reason is missing' 1 'Design' \
  "$(issue 300 ready-for-agent $'## First caller\nCI.\n\n## Design\nDesign: not needed because …')"
check 'both parts missing names both' 1 'Design' \
  "$(issue 300 ready-for-agent 'Just a body.')"
check 'parts given only in an agent brief comment count' 0 '' \
  "$(issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n**Summary:** x\n**First caller:** the story player\n**Design:** Design: not needed because it is a bug fix in place.')"
check 'the natural brief form "**Design:** not needed because" counts' 0 '' \
  "$(issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n**First caller:** the story player\n**Design:** not needed because it is a bug fix in place.')"
check 'headings match regardless of case and a trailing colon' 0 '' \
  "$(issue 300 ready-for-agent $'## First Caller:\nCI.\n\n## DESIGN\nDesign: not needed because it is docs only.')"
check 'brief fields may be list items' 0 '' \
  "$(issue 300 ready-for-agent 'Report.' $'## Agent Brief\n\n- **First caller:** CI\n- **Design:** not needed because it is docs only.')"
check 'a design part naming a present Decision counts' 0 '' \
  "$(issue 300 ready-for-agent $'## First caller\nCI.\n\n## Decision\n\n1. Fail the test.\n\n## Design\n\nSettled by the `## Decision` above.')"
check 'a design part naming an absent Decision is missing' 1 'Decision' \
  "$(issue 300 ready-for-agent $'## First caller\nCI.\n\n## Design\n\nSettled by the `## Decision` above.')"
check 'a design part naming an empty Decision is missing' 1 'Decision' \
  "$(issue 300 ready-for-agent $'## First caller\nCI.\n\n## Decision\n\n## Design\n\nSettled by the `## Decision` above.')"
check 'a Decision given only in an agent brief comment counts' 0 '' \
  "$(issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n**Decision:** fail the test\n**First caller:** CI\n**Design:** settled by the Decision above.')"
check 'a Decision with no design part naming it is not the design' 1 'Design' \
  "$(issue 300 ready-for-agent $'## First caller\nCI.\n\n## Decision\n\n1. Fail the test.\n\n## Design\n\nTBD')"
check 'the Decision is named regardless of case' 0 '' \
  "$(issue 300 ready-for-agent $'## First caller\nCI.\n\n## Decision\n\n1. Fail the test.\n\n## Design\n\nsettled by the decision above.')"
check 'a bare issue number is not a design note' 1 'Design' \
  "$(issue 300 ready-for-agent $'## First caller\nCI.\n\n## Design\nTBD, waiting on #250')"
check 'an ADR link counts as the design' 0 '' \
  "$(issue 300 ready-for-agent $'## First caller\nCI.\n\n## Design\nSee docs/adr/0006-design-before-implementation.md')"
check 'a comment that is not an agent brief does not count' 1 'First caller' \
  "$(issue 300 ready-for-agent 'Original report.' $'**First caller:** someone\n**Design:** Design: not needed because reasons given.')"
parts=$'**First caller:** CI\n**Design:** not needed because it is docs only.'
brief=$'## Agent Brief\n\n**Desired behavior:**\nThe player stops at the end.\n\n'"$parts"
check "another account's agent brief does not count" 1 'First caller' "$(association=NONE issue 300 ready-for-agent 'Original report.' "$brief")"
check "a comment of no known author does not count" 1 'First caller' \
  "$(issue 300 ready-for-agent 'Original report.' "$brief" | jq 'del(.comments[].authorAssociation)')"
check "another account's body does not count" 1 'by the repository owner'"'"'s account' "$(author=mira issue 300 ready-for-agent "$complete")"
check "both parts are missing from another account's body" 1 $'comment by the repository owner\'s account, as another account opened the issue\nDesign: ' \
  "$(author=mira issue 300 ready-for-agent "$complete")"
check "the owner's agent brief makes another account's issue ready" 0 '' "$(author=mira issue 300 ready-for-agent 'Original report.' "$brief")"
check "a brief without a requirement leaves another account's issue unready" 1 'Requirement' \
  "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n'"$parts")"
check 'an empty requirement is missing' 1 'Requirement' \
  "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n**Desired behavior:**\n\n'"$parts")"
check 'an empty requirement in a list is missing' 1 'Requirement' \
  "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n- **Desired behavior:**\n- **First caller:** CI\n- **Design:** not needed because it is docs only.')"
check 'an empty requirement section is missing' 1 'Requirement' \
  "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n'"$parts"$'\n\n## Desired behavior\n\n## Notes\nNone.')"
check 'a requirement section holding only other fields is missing' 1 'Requirement' \
  "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n## Desired behavior\n\n'"$parts")"
while IFS= read -r empty; do
  check "a requirement of only '$empty' is missing" 1 'Requirement' \
    "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n**Desired behavior:**\n'"$empty"$'\n\n'"$parts")"
done <<'EMPTY'
<!-- fill in -->
---
-
### On pause
**Out of scope** the export
+ **Category:** bug
1. **Summary:** the player
EMPTY
while IFS= read -r other; do
  check "an empty requirement before '$other' is missing" 1 'Requirement' \
    "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n'"$parts"$'\n**Desired behavior:**\n'"$other")"
done <<'OTHER'
**Notes:** x
**Blocked by:** #5
**Blocked by**: #5
<!-- fill in
OTHER
check 'an empty requirement in a list before any other item is missing' 1 'Requirement' \
  "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n'"$parts"$'\n- **Desired behavior:**\n- **Notes:** x')"
check 'a requirement of labelled items below its own list item counts' 0 '' \
  "$(author=mira issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n'"$parts"$'\n- **Desired behavior:**\n  - **On pause:** the player stops')"
check "an unclosed comment in one brief leaves the next one whole" 0 '' \
  "$(author=mira issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n<!-- old' "$brief")"
check 'a requirement of only a comment over two lines is missing' 1 'Requirement' \
  "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n**Desired behavior:**\n<!-- fill\nin -->\n\n'"$parts")"
check "a requirement in another account's comment does not count" 1 'Requirement' \
  "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n'"$parts" "$brief" | jq '.comments[1].authorAssociation = "NONE"')"
check 'a requirement on the line of its field counts' 0 '' \
  "$(author=mira issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n**Desired behavior:** the player stops.\n'"$parts")"
check 'a requirement that opens with bold text counts' 0 '' \
  "$(author=mira issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n**Desired behavior:**\n**Always** stop.\n\n'"$parts")"
check 'a requirement of labelled list items counts' 0 '' \
  "$(author=mira issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n**Desired behavior:**\n- **On pause:** the player stops\n\n'"$parts")"
check 'a requirement under a subheading counts' 0 '' \
  "$(author=mira issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n'"$parts"$'\n\n## Desired behavior\n\n### On pause\nThe player stops.')"
check 'a requirement in its own section counts' 0 '' \
  "$(author=mira issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n'"$parts"$'\n\n## Desired behavior\n\nThe player stops.')"
check "a brief on the owner's own issue needs no requirement" 0 '' \
  "$(issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n'"$parts")"
check "another account's body adds nothing to the owner's agent brief" 1 'Design' \
  "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n**First caller:** CI')"
check "another account's agent brief on its own issue does not count" 1 'First caller' \
  "$(author=mira association=NONE issue 300 ready-for-agent "$complete" "$brief")"
check 'a body by GitHub Actions counts' 0 '' "$(author=app/github-actions issue 300 ready-for-agent "$complete")"
check 'a body by another app does not count' 1 'First caller' "$(author=app/renovate issue 300 ready-for-agent "$complete")"
check 'a body by an account named as the bot does not count' 1 'First caller' "$(author=github-actions issue 300 ready-for-agent "$complete")"
check 'a body of no known author does not count' 1 'First caller' "$(issue 300 ready-for-agent "$complete" | jq 'del(.author)')"
check 'a body of no known repository does not count' 1 'First caller' "$(issue 300 ready-for-agent "$complete" | jq 'del(.url)')"
check 'a body of neither a known author nor repository does not count' 1 'First caller' \
  "$(issue 300 ready-for-agent "$complete" | jq 'del(.author, .url)')"
check 'a low issue number exempts nothing' 1 'First caller' "$(issue 125 ready-for-agent 'Just a body.')"
check 'an issue without ready-for-agent is skipped' 0 '' "$(issue 300 needs-design 'Just a body.')"
check 'a ready-for-human issue is skipped' 0 '' "$(issue 300 ready-for-human 'Just a body.')"
check 'an issue without labels is skipped' 0 '' "$(issue 300 '' 'Just a body.')"
check 'an epic is skipped' 0 '' "$(issue 300 'ready-for-agent,epic:1' 'Just a body.')"
check 'unreadable input is a usage error' 2 'expected the JSON' 'not json'

finish_tests
