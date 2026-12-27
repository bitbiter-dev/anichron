#!/usr/bin/env bash
# Usage: scripts/issue-readiness.sh < issue.json
#
# Reads `gh issue view <n> --json number,url,author,labels,body,comments` on stdin and
# checks that a `ready-for-agent` issue carries the parts that
# .claude/docs/design-process.md ("What every issue carries") requires: a first
# caller and a design part, in the issue body or in an `## Agent Brief` comment
# the repository owner's account wrote. The body counts only when that account
# or GitHub Actions opened the issue ("Whose comments count"); on any other
# issue the brief must state the requirement too.
# A design part that names the Decision needs a non-empty `## Decision` there too.
#
# Exit 0: ready, or not subject to the check (not ready-for-agent, or an epic).
# Exit 1: parts missing, one per line on stdout. Exit 2: unreadable input.
set -euo pipefail

if ! issue=$(jq -e 'select(type == "object" and has("number"))' 2>/dev/null); then
  echo 'expected the JSON of `gh issue view --json number,url,author,labels,body,comments`' >&2
  exit 2
fi

labels=$(jq -r '[.labels[]?.name] | join("\n")' <<<"$issue")

grep -qx 'ready-for-agent' <<<"$labels" || exit 0
grep -q '^epic:' <<<"$labels" && exit 0

own=$(jq '(.author.login // "") as $author | $author != "" and ($author == "app/github-actions" or $author == ((.url // "") | split("/")[3]))' <<<"$issue")

# HTML comments count for nothing; one left open runs to the end of its text.
texts=$(jq -r --argjson own "$own" '
  def visible: gsub("(?<code>`[^`\n]*`)|<!--[\\s\\S]*?(-->|\\z)"; .code // "");
  [if $own then .body // "" else "" end]
    + [.comments[]? | select(.authorAssociation == "OWNER") | .body | select(test("(?m)^## Agent Brief"))]
  | map(visible) | join("\n\n## \n\n")' <<<"$issue")

# The text of every `## <name>` section and `**<name>:**` field, matched
# case-insensitively, without subheadings. Both end at the next `##` heading or
# brief field; a field also ends at any other `**Name:**` line, except a list
# item below it, which is part of its text.
part() {
  awk -v name="$(tr '[:upper:]' '[:lower:]' <<<"$1")" '
    BEGIN {
      marker = "^[[:space:]]*(([-*+]|[0-9]+[.])[[:space:]]+)?\\*\\*"
      heading = "^##[[:space:]]+" name ":?[[:space:]]*$"
      field = marker name ":?\\*\\*:?"
      any_field = marker "[^*]+(:\\*\\*|\\*\\*:)"
      brief_field = marker "(category|summary|current behavior|desired behavior|key interfaces|acceptance criteria|out of scope|first caller|design|decision):?\\*\\*"
    }
    { line = tolower($0); match(line, /^[[:space:]]*/); indent = RLENGTH; listed = line !~ /^[[:space:]]*\*\*/ }
    line ~ heading { inside = 1; in_field = 0; next }
    line ~ field {
      inside = 1; in_field = 1; field_listed = listed; field_indent = indent
      match(line, field); print substr($0, RLENGTH + 1); next
    }
    line ~ brief_field || /^##?[[:space:]]/ { inside = 0 }
    in_field && line ~ any_field && (!listed || (field_listed && indent <= field_indent)) { inside = 0 }
    inside && !/^###/
  ' <<<"$texts"
}

# Whether a part says anything: a dash or other bare punctuation does not.
filled() { grep -q '[^[:space:][:punct:]]' <<<"$(part "$1")"; }

missing=()

if [ "$own" != true ] && ! filled 'Desired behavior'; then
  missing+=('Requirement: a non-empty "**Desired behavior:**" field or "## Desired behavior" section')
fi

if ! filled 'First caller'; then
  missing+=('First caller: a non-empty "## First caller" section or "**First caller:**" field')
fi

design=$(part 'Design')
if ! grep -Eiq '(^|[^[:alnum:]])not needed because[[:space:]]+[^[:space:]]+[[:space:]]+[^[:space:]]|#issuecomment-[0-9]+|docs/adr/[0-9]{4}-' <<<"$design" &&
  ! { grep -Eiq '(^|[^[:alnum:]])decision([^[:alnum:]]|$)' <<<"$design" &&
    filled 'Decision'; }; then
  missing+=('Design: a "## Design" section or "**Design:**" field with a link to the approved design note (an #issuecomment link) or an ADR, one naming the non-empty "## Decision" section or "**Decision:**" field that settles it, or "Design: not needed because <reason>"')
fi

if [ "${#missing[@]}" -gt 0 ]; then
  [ "$own" = true ] || missing=("${missing[@]/%/, in an \"## Agent Brief\" comment by the repository owner\'s account, as another account opened the issue}")
  printf '%s\n' "${missing[@]}"
  exit 1
fi
