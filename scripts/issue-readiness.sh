#!/usr/bin/env bash
# Usage: scripts/issue-readiness.sh < issue.json
#
# Reads `gh issue view <n> --json number,url,author,labels,body,comments` on stdin and
# checks that a `ready-for-agent` issue carries the parts that
# .claude/docs/design-process.md ("What every issue carries") requires: a first
# caller and a design part, in the issue body or in an `## Agent Brief` comment
# the repository owner's account wrote. The body counts only when that account
# or GitHub Actions opened the issue ("Whose comments count"); on any other
# issue the brief must state the requirement too. Only visible text fills a part.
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

missing=$(jq -r --argjson own "$own" '
  def item: "(?:[-*+]|[0-9]+[.)])";
  def marker: "^(?:[ \\t>]|(?:" + item + "|\\[[ xX]\\])(?=[ \\t]|$))*";
  def heading: marker + "(?:#{1,6}(?:[ \\t]|$)|<h[1-6]\\b)";
  def rule: "^[ \\t]*([-*_])(?:[ \\t]*\\1){2,}[ \\t]*$";
  def labelled: marker + "[^\\p{L}\\p{N}*_`]*(?<e>[*]{2,3}|_{2,3}|[*_](?=\\S))(?:(?!\\k<e>).)+?(?::[ \\t*_]*\\k<e>|\\k<e>[ \\t]*:)";
  def brief_field: marker + "(?<e>[*]{1,3}|_{1,3})(?:category|summary|current behavior|desired behavior|key interfaces|acceptance criteria|out of scope|first caller|design|decision):?[ \\t]*\\k<e>";
  def code_span: "(?<code>(?<!`)(?<ticks>`+)(?!`)[^\\n]+?(?<!`)\\k<ticks>(?!`))";

  def fences_and_comments_dropped:
    gsub("(?m)(?<fence>" + marker + "(?<ticked>`{3,}(?=[^`\\n]*$)|~{3,})[^\\n]*(?:\\n[\\s\\S]*?(?:^[ \\t>]*\\k<ticked>[`~]*[ \\t]*$|\\z)|\\z))"
      + "|" + code_span
      + "|<!--[\\s\\S]*?(?:-->|\\z)";
      if .fence then "***" else (.code // "" | gsub("<!--.*?-->"; "")) end);

  def markup_dropped:
    gsub("(?m)" + code_span
      + "|</?(?:(?<bold>b|strong)|(?<italic>i|em))(?:\\s[^<>]*)?>"
      + "|(?<heading><h[1-6]\\b)[^<>]*>"
      + "|</?[a-z][a-z0-9-]*(?:\\s(?:\"[^\"]*\"|[^<>\"])*)?/?>|<[!?][^<>]*>"
      + "|&(?:#[0-9]+|#x[0-9a-f]+|[a-z][a-z0-9]*);"
      + "|!\\[[^\\]\\n]*\\]\\((?:\\([^()\\n]*\\)|[^()\\n])*\\)"
      + "|^[ \\t>]*\\[[^\\]\\n]+\\]:[^\\n]*$";
      .code // (if .heading then "\(.heading)>" elif .bold then "__" elif .italic then "_" else "" end); "i")
    | gsub("\\[\\s*\\]\\([^)\\n]*\\)"; "");

  def footer_dropped:
    gsub("(?m)(?:^[ ]{0,3}-{3,}[ \\t]*\\n\\s*)?^[^\\p{L}\\p{N}\\n]*Generated with \\[?Claude Code[^\\n]*$"; "***"; "i");

  # An underlined heading over nothing is text above a rule.
  def underlined_headings_emptied:
    gsub("(?m)^(?![ \\t]*(?:[>#*_|+-]|[0-9]+[.)]))[^\\n]*\\S[^\\n]*\\n[ ]{0,3}(?:=+|-+)[ \\t]*$(?!\\s*(?:#|\\z))"; "## ");

  def visible:
    gsub("\\r\\n?"; "\n") | fences_and_comments_dropped | markup_dropped | footer_dropped | underlined_headings_emptied;

  def ends_field: test(heading; "i") or test(rule) or test(labelled) or test(brief_field; "i");
  def goes_on_with_list: test("^[ \\t]*" + item + "[ \\t]|^[ \\t]{2,}\\S");

  def take($line):
    if .in == "section" then
      if $line | test("^ {0,3}##?(?:[ \\t]|$)") or test(brief_field; "i") then .in = null
      elif $line | test(heading) then .
      else .lines += [$line] end
    elif .in == "field" then
      if $line | test("^[ \\t>]*$") then .after_blank = .started
      elif ($line | ends_field) then .in = null
      elif .after_blank and ((.list and ($line | goes_on_with_list)) | not) then .in = null
      else
        (if .started then . else .started = true | .list = ($line | test("^[ \\t>]*" + item + "(?:[ \\t]|$)")) end)
        | .after_blank = false | .lines += [$line]
      end
    else . end;

  # The lines of every `## <name>` section and `**<name>:**` field.
  def part($name):
    "^##[ \\t]+\($name):?[ \\t]*$" as $section
    | "^[ \\t]*(?:(?:[-*+]|[0-9]+[.])[ \\t]+)?[*]{2}\($name):?[*]{2}:?" as $field
    | reduce (split("\n")[]) as $line ({in: null, lines: []};
        if $line | test($section; "i") then .in = "section"
        elif $line | test($field; "i") then
          . + {in: "field", started: false, list: false, after_blank: false} | take($line | sub($field; ""; "i"))
        else take($line) end)
    | .lines;

  def filled: any(.[]; sub(marker; "") | test("[\\p{L}\\p{N}]"));

  def form($name):
    "a \"**\($name):**\" field with text on its line or in the paragraph or list directly below it, before any labelled line, or a \"## \($name)\" section with text";

  ([if $own then .body // "" | visible else empty end]
    + [.comments[]? | select(.authorAssociation == "OWNER") | .body // "" | visible | select(test("(?m)^## Agent Brief"))]
    | join("\n\n## \n\n")) as $texts
  | ($texts | part("Design")) as $design
  | [
      (if $own or ($texts | part("Desired behavior") | filled) then empty else "Requirement: " + form("Desired behavior") end),
      (if $texts | part("First caller") | filled then empty else "First caller: " + form("First caller") end),
      (if any($design[]; test("(?:^|[^\\p{L}\\p{N}])not needed because\\s+\\S+\\s+\\S|#issuecomment-[0-9]+|docs/adr/[0-9]{4}-"; "i"))
        or (any($design[]; test("(?:^|[^\\p{L}\\p{N}])decision(?:[^\\p{L}\\p{N}]|$)"; "i")) and ($texts | part("Decision") | filled))
      then empty
      else "Design: " + form("Design") + ": a link to the approved design note (an #issuecomment link) or an ADR, the name of the \"Decision\" field or section, itself with text, that settles it, or \"not needed because <reason>\"" end)
    ]
  | .[] + (if $own then "" else ", in an \"## Agent Brief\" comment by the repository owner\u0027s account, as another account opened the issue" end)
' <<<"$issue")

if [ -n "$missing" ]; then
  printf '%s\n' "$missing"
  exit 1
fi
