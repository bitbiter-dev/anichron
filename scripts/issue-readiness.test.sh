#!/usr/bin/env bash
# Tests for issue-readiness.sh. Run: scripts/verify.sh script-tests scripts/issue-readiness.test.sh
#
# GitHub's HTML for each text is in scripts/fixtures/issue-readiness.json. After
# a changed text, run with RECORD_MARKDOWN=1: it asks GitHub for every one again
# (needs gh, signed in).
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/issue-readiness.sh"
tmp=$(mktemp -d)
trap 'rm -rf "$tmp"' EXIT

export MARKDOWN_FIXTURE="$here/fixtures/issue-readiness.json"
if [ -n "${RECORD_MARKDOWN:-}" ]; then
  MARKDOWN_RECORDER=$(command -v gh) || exit
  export MARKDOWN_RECORDER
  echo '{}' >"$MARKDOWN_FIXTURE"
fi
export PATH="$here/fixtures/fake-markdown:$PATH"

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
- **Notes:** x
  - **Blocked by:** #5
<!-- fill in
OTHER
check "an unclosed comment in an older brief leaves the newest one whole" 0 '' \
  "$(author=mira issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n<!-- old' "$brief")"
check "an unclosed comment in the body leaves the newest brief whole" 0 '' \
  "$(issue 300 ready-for-agent '<!-- old' "$brief")"
check 'parts spread over two briefs are missing' 1 'Requirement' \
  "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n**Desired behavior:** A wish.' $'## Agent Brief\n\n'"$parts")"
check 'a complete older brief does not fill the newest one' 1 'Requirement' \
  "$(author=mira issue 300 ready-for-agent "$complete" "$brief" $'## Agent Brief\n\n**Desired behavior:**\n\n'"$parts")"
check "an older brief adds nothing on the owner's own issue" 1 'Design' \
  "$(issue 300 ready-for-agent 'Original report.' "$brief" $'## Agent Brief\n\n**First caller:** CI')"
check "the body and the newest brief share the parts of the owner's own issue" 0 '' \
  "$(issue 300 ready-for-agent $'## First caller\nCI.' $'## Agent Brief\n\n**Design:** not needed because it is docs only.')"
check 'a complete newest brief makes up for an older one' 0 '' \
  "$(author=mira issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n**Desired behavior:**' "$brief")"
check 'a later comment that only names or quotes a brief is not the newest one' 0 '' \
  "$(author=mira issue 300 ready-for-agent 'Original report.' "$brief" 'See the Agent Brief.' $'> ## Agent Brief\n> **First caller:**' $'```\n## Agent Brief\n```')"
while IFS= read -r heading; do
  check "'$heading' is the newest brief" 1 'Requirement' \
    "$(author=mira issue 300 ready-for-agent 'Original report.' "$brief" "$heading"$'\n\n**First caller:** CI')"
done <<'HEADINGS'
## Agent brief
## AGENT BRIEF
## **Agent** Brief
## _Agent Brief_
## Agent Brief (second)
HEADINGS
while IFS= read -r heading; do
  check "a newer '$heading' is refused" 1 'Agent brief: a newer comment names one in the heading' \
    "$(author=mira issue 300 ready-for-agent 'Original report.' "$brief" "$heading"$'\n\n'"$parts")"
  check "an older '$heading' changes nothing" 0 '' \
    "$(author=mira issue 300 ready-for-agent 'Original report.' "$heading"$'\n\n'"$parts" "$brief")"
done <<'HEADINGS'
### Agent Brief
## Updated Agent Brief
# The **agent** brief
HEADINGS
check 'one with no brief before it is refused too' 1 '"Updated Agent Brief"' \
  "$(issue 300 ready-for-agent "$complete" $'## Updated Agent Brief\n\nA text.')"
check 'a newer heading that names no agent brief changes nothing' 0 '' \
  "$(author=mira issue 300 ready-for-agent 'Original report.' "$brief" $'## Agent briefing\n\nThe agent brief stands.')"
check "another account's newer brief changes nothing" 0 '' \
  "$(author=mira issue 300 ready-for-agent 'Original report.' "$brief" $'## Agent Brief\n\n**First caller:**' | jq '.comments[1].authorAssociation = "NONE"')"
check 'a requirement of only a comment over two lines is missing' 1 'Requirement' \
  "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n**Desired behavior:**\n<!-- fill\nin -->\n\n'"$parts")"
check "a requirement in another account's comment does not count" 1 'Requirement' \
  "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n'"$parts" "$brief" | jq '.comments[1].authorAssociation = "NONE"')"
check 'a requirement on the line of its field counts' 0 '' \
  "$(author=mira issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n**Desired behavior:** the player stops.\n'"$parts")"
check 'a requirement that opens with bold text counts' 0 '' \
  "$(author=mira issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n**Desired behavior:**\n**Always** stop.\n\n'"$parts")"
check 'a requirement with labelled list items below its text counts' 0 '' \
  "$(author=mira issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n**Desired behavior:** the player stops:\n- **On pause:** at once\n\n'"$parts")"
check 'an empty first caller before another named item is missing' 1 'First caller' \
  "$(issue 300 ready-for-agent $'**First caller:**\n- **Notes:** x\n\n**Design:** not needed because it is docs only.')"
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
footer='🤖 Generated with [Claude Code](https://claude.com/claude-code)'
fence='```'

# refused <label> <text>: an empty requirement, first caller or design followed by <text> is missing
refused() {
  check "an empty requirement before $1 is missing" 1 'Requirement' \
    "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n'"$parts"$'\n\n**Desired behavior:**\n'"$2")"
  check "an empty requirement a line above $1 is missing" 1 'Requirement' \
    "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n'"$parts"$'\n\n**Desired behavior:**\n\n'"$2")"
  check "an empty first caller before $1 is missing" 1 'First caller' \
    "$(issue 300 ready-for-agent $'**Design:** not needed because it is docs only.\n\n**First caller:**\n'"$2")"
  check "an empty design before $1 is missing" 1 'Design' \
    "$(issue 300 ready-for-agent $'**First caller:** CI\n\n**Design:**\n'"$2"$' docs/adr/0006-design.md')"
}
while IFS= read -r line; do
  refused "'$line'" "$line"
done <<'LINES'
- [ ] **Blocked by:** #5
- [x] **Blocked by:** #5
1) **Blocked by:** #5
> **Blocked by:** #5
> - **Blocked by:** #5
***Blocked by:*** #5
__Blocked by:__ #5
*Blocked by:* #5
_Blocked by_: #5
**_Blocked by:_** #5
**Blocked by** : #5
<b>Blocked by:</b> #5
<b class="x">Blocked by:</b> #5
** Blocked by:** #5
~~**Blocked by:**~~ #5
⚠️ **Blocked by:** #5
LINES
while IFS= read -r nothing; do
  check "a requirement of only '$nothing' is missing" 1 'Requirement' \
    "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n**Desired behavior:**\n'"$nothing"$'\n\n'"$parts")"
  check "a first caller section of only '$nothing' is missing" 1 'First caller' \
    "$(issue 300 ready-for-agent $'## First caller\n'"$nothing"$'\n\n## Design\nDesign: not needed because it is docs only.')"
done <<'NOTHING'
[//]: # (fill in)
&nbsp;
&#160;
<br>
<span title="fill in"></span>
`<!-- fill in -->`
`` <!-- fill in --> ``
![fill in](https://example.org/a.png)
[](https://example.org)
[![Build](https://example.org/a.png)](https://example.org)
![fill in](https://example.org/a_(1).png)
<img alt="a > b" src="x">
- [x]
1.
🤖
![fill in][img]
![fill [in] now](https://example.org/a.png)
<img alt='a > b'>
<img alt='fill in' src='x'>
[](https://example.org#issuecomment-1)
&#x3164;
NOTHING
while IFS= read -r nothing; do
  printf -v nothing '%b' "$nothing"
  for gap in $'\n' $'\n\n'; do
    check "a requirement of only ${nothing@Q} after ${gap@Q} is missing" 1 'Requirement' \
      "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n**Desired behavior:**'"$gap$nothing"$'\n\n'"$parts")"
    check "a first caller section of only ${nothing@Q} after ${gap@Q} is missing" 1 'First caller' \
      "$(issue 300 ready-for-agent $'## First caller'"$gap$nothing"$'\n\n## Design\nDesign: not needed because it is docs only.')"
  done
done <<'NOTHING'
[//]: #\n"fill in"
[//]:\n# "fill in"
[//]:\nhttps://example.org/fill-in
![fill in][img]\n\n[img]: https://example.org/a.png
![fill in][]\n\n[fill in]: https://example.org/a.png
![fill\nin](https://example.org/a.png)
![fill\nin][img]\n\n[img]: https://example.org/a.png
> [!NOTE]\n> ![fill in](https://example.org/a.png)
NOTHING
while IFS= read -r heading; do
  printf -v heading '%b' "$heading"
  check "the text below ${heading@Q} is not the requirement section's" 1 'Requirement' \
    "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n'"$parts"$'\n\n## Desired behavior\n\n'"$heading")"
done <<'HEADINGS'
<h2>Blocked by</h2>\n\nThe export.
<h1>Blocked by</h1>\nThe export.
> ## Blocked by\n> The export.
> ## Blocked by\n\nThe export.
- ## Blocked by\n  The export.
1. # Blocked by\n\nThe export.
**Blocked by**\n---\nThe export.
**Blocked by**\n===\nThe export.
Blocked by\n---\n### Who\nThe export.
HEADINGS
refused 'the footer' "$footer"
refused 'a rule and the footer' $'---\n'"$footer"
refused 'a subheading' $'### Blocked by\nThe export.'
refused 'an underlined heading' $'Blocked by\n---\nThe export.'
refused 'an underlined heading in bold' $'**Blocked by**\n---\nThe export.'
refused 'an underlined heading in bold over equals signs' $'**Blocked by**\n===\nThe export.'
refused 'an underlined heading in italics' $'_Blocked by_\n---\nThe export.'
refused 'an underlined heading above a subheading' $'Blocked by\n---\n### Who\nThe export.'
refused 'an HTML heading' $'<h2>Blocked by</h2>\n\nThe export.'
refused 'a quoted heading' $'> ### Blocked by\n> The export.'
refused 'an empty code fence' "$fence"$'text\n'"$fence"
refused 'a code fence' "$fence"$'text\nThe player stops.\n'"$fence"
refused 'a code fence in a checkbox' $'- [ ] '"$fence"$'\nThe player stops.\n'"$fence"
refused 'a tilde fence' $'~~~\nThe player stops.\n~~~'
refused 'a fence that holds a shorter one' "$fence"$'`\n'"$fence"$'\nThe player stops.\n'"$fence"$'`'
refused 'an unclosed code fence' "$fence"$'\nThe player stops.'
refused 'a code fence and a later paragraph' "$fence"$'\nx\n'"$fence"$'\nThe export.'
check 'a first caller section of only the footer is missing' 1 'First caller' \
  "$(issue 300 ready-for-agent $'## Design\nDesign: not needed because it is docs only.\n\n## First caller\n\n'"$footer")"
check 'a brief quoted in a code fence is missing' 1 'Requirement' \
  "$(author=mira issue 300 ready-for-agent "$complete" "$fence"$'\n'"$brief"$'\n'"$fence")"
check 'a field on the line of an empty one does not fill it' 1 'Requirement' \
  "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n'"$parts"$'\n**Desired behavior:** **Blocked by:** #5')"
check 'a later paragraph does not settle the design' 1 'Design' \
  "$(issue 300 ready-for-agent $'**First caller:** CI\n\n**Design:** TBD.\n\nSee docs/adr/0006-design-before-implementation.md')"
check 'a later paragraph does not fill a dash' 1 'First caller' \
  "$(issue 300 ready-for-agent $'**Design:** not needed because it is docs only.\n\n**First caller:** -\n\nThe export.')"
check 'a paragraph after an empty list does not fill it' 1 'First caller' \
  "$(issue 300 ready-for-agent $'**Design:** not needed because it is docs only.\n\n**First caller:**\n-\n\nThe export.')"
check 'the message says which form a requirement needs' 1 'directly below it, before any labelled line' \
  "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n**Desired behavior:**\n- **On pause:** at once\n\n'"$parts")"

while IFS= read -r stated; do
  check "a requirement of '$stated' counts" 0 '' \
    "$(author=mira issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n'"$parts"$'\n\n**Desired behavior:**\n\n'"$stated"$'\n\n'"$footer")"
done <<'STATED'
The player stops.
- The player stops.
- [ ] The player stops.
1) The player stops.
> The player stops.
**Always** stop: at once.
`<video>` stops.
Der Spieler hält an.
プレーヤーは止まる。
STATED
check 'a requirement right above a rule and the footer counts' 0 '' \
  "$(author=mira issue 300 ready-for-agent 'Original report.' $'## Agent Brief\n\n'"$parts"$'\n\n**Desired behavior:**\nThe player stops.\n---\n'"$footer")"
check 'text underlined right above the next section is a heading' 1 'First caller' \
  "$(issue 300 ready-for-agent $'## First caller\nCI job.\n---\n## Design\nDesign: not needed because it is docs only.')"
while IFS= read -r field; do
  check "'$field' opens the part it shows" 0 '' \
    "$(issue 300 ready-for-agent "$field"$' CI\n\n**Design:** not needed because it is docs only.')"
done <<'FIELDS'
1) **First caller:**
__First caller:__
<b>First caller:</b>
FIELDS
while IFS= read -r unread; do
  check "'$unread' opens no part" 1 'First caller' \
    "$(issue 300 ready-for-agent "$unread"$' CI\n\n**Design:** not needed because it is docs only.')"
done <<'UNREAD'
> **First caller:**
*First caller:*
`**First caller:**`
\*\*First caller:\*\*
UNREAD
check 'a link to the design note behind other text counts' 0 '' \
  "$(issue 300 ready-for-agent $'**First caller:** CI\n\n**Design:** [the note](https://github.com/o/r/issues/300#issuecomment-1)')"
check 'a link whose address names a decision does not name the Decision' 1 'Design' \
  "$(issue 300 ready-for-agent $'## First caller\nCI.\n\n## Decision\nFail.\n\n## Design\n[TBD](https://example.org/decision)')"
check 'a design in the list right below its text counts' 0 '' \
  "$(issue 300 ready-for-agent $'**First caller:** CI\n\n**Design:** Approved:\n- https://github.com/o/r/issues/300#issuecomment-1')"
check 'a design in a list below a later paragraph does not count' 1 'Design' \
  "$(issue 300 ready-for-agent $'**First caller:** CI\n\n**Design:** TBD.\n\nSee also:\n- docs/adr/0006-design-before-implementation.md')"
check 'a design in a second list does not count' 1 'Design' \
  "$(issue 300 ready-for-agent $'**First caller:** CI\n\n**Design:** TBD:\n- One table.\n\n1. See docs/adr/0006-design-before-implementation.md')"
for heading in 'Blocked by' '**Blocked by**'; do
  for rule in --- ===; do
    check "an empty requirement in a paragraph underlined below '$heading' with $rule is missing" 1 'Requirement' \
      "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n**Summary:** x\n'"$parts"$'\n**Desired behavior:**\n'"$heading"$'\n'"$rule"$'\nThe export.')"
  done
done
check 'a requirement section of only a subheading over two lines is missing' 1 'Requirement' \
  "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n'"$parts"$'\n\n## Desired behavior\n\n### Who<br>When')"
check 'a field in a table opens no part' 1 'Requirement' \
  "$(author=mira issue 300 ready-for-agent "$complete" $'## Agent Brief\n\n'"$parts"$'\n\n| Field | Value |\n|---|---|\n| **Desired behavior:** |  |\n| Blocked by | the export |')"
check 'a design in a later item of its list counts' 0 '' \
  "$(issue 300 ready-for-agent $'**First caller:** CI\n\n**Design:**\n- One table.\n\n- See docs/adr/0006-design-before-implementation.md')"
check 'a design on the second line of its paragraph counts' 0 '' \
  "$(issue 300 ready-for-agent $'**First caller:** CI\n\n**Design:** One table,\nsee docs/adr/0006-design-before-implementation.md')"
check 'an autolink to the design note counts' 0 '' \
  "$(issue 300 ready-for-agent $'**First caller:** CI\n\n**Design:** <https://github.com/o/r/issues/300#issuecomment-1>')"
check 'text beside a code fence in a section counts' 0 '' \
  "$(issue 300 ready-for-agent $'## First caller\n'"$fence"$'\nx\n'"$fence"$'\nCI.\n\n## Design\nDesign: not needed because it is docs only.')"
check 'Windows line ends change nothing' 0 '' \
  "$(author=mira issue 300 ready-for-agent 'Original report.' "${brief//$'\n'/$'\r\n'}")"
check 'Windows line ends fill nothing' 1 'First caller' \
  "$(issue 300 ready-for-agent $'**Design:** TBD.\r\n\r\n**First caller:**\r\n\r\n### Blocked by\r\n#5')"
check 'a low issue number exempts nothing' 1 'First caller' "$(issue 125 ready-for-agent 'Just a body.')"
check 'an issue without ready-for-agent is skipped' 0 '' "$(issue 300 needs-design 'Just a body.')"
check 'a ready-for-human issue is skipped' 0 '' "$(issue 300 ready-for-human 'Just a body.')"
check 'an issue without labels is skipped' 0 '' "$(issue 300 '' 'Just a body.')"
check 'an epic is skipped' 0 '' "$(issue 300 'ready-for-agent,epic:1' 'Just a body.')"
check 'unreadable input is a usage error' 2 'expected the JSON' 'not json'
echo '{}' >"$tmp/unrendered.json"
MARKDOWN_FIXTURE="$tmp/unrendered.json" MARKDOWN_RECORDER='' \
  check 'a body GitHub did not render is an error' 2 'GitHub did not render the text' "$(issue 300 ready-for-agent "$complete")"
MARKDOWN_FIXTURE="$tmp/unrendered.json" MARKDOWN_RECORDER='' \
  check 'a brief GitHub did not render is an error' 2 'GitHub did not render the text' "$(author=mira issue 300 ready-for-agent '' "$brief")"

finish_tests
