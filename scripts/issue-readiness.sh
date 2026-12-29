#!/usr/bin/env bash
# Usage: scripts/issue-readiness.sh < issue.json
#
# Reads `gh issue view <n> --json number,url,author,labels,body,comments` on stdin and
# checks that a `ready-for-agent` issue carries the parts that
# .claude/docs/design-process.md ("What every issue carries") requires: a first
# caller and a design part, in the issue body or in the newest `## Agent Brief`
# comment the repository owner's account wrote. The body counts only when that
# account or GitHub Actions opened the issue ("Whose comments count"); on any
# other issue that one brief must carry every part, the requirement too.
# A design part that names the Decision needs a non-empty `## Decision` there too.
#
# A brief's heading may differ in case and emphasis. The issue is refused when a
# comment of the owner newer than its brief names an agent brief in any other
# heading (`### Agent Brief`), since it may be meant as the newest one.
#
# Only visible text fills a part: GitHub renders the text (`gh api markdown`),
# and the parts are read from its HTML. Code blocks, the footer, and an image,
# comment or fence GitHub shows as typed fill nothing. Known to stay open: any
# other text counts, placeholder words and an attached video's name included.
#
# Exit 0: ready, or not subject to the check (not ready-for-agent, or an epic).
# Exit 1: parts missing, one per line on stdout. Exit 2: unreadable input, or
# GitHub did not render a text.
set -euo pipefail

if ! issue=$(jq -e 'select(type == "object" and has("number"))' 2>/dev/null); then
  echo 'expected the JSON of `gh issue view --json number,url,author,labels,body,comments`' >&2
  exit 2
fi

labels=$(jq -r '[.labels[]?.name] | join("\n")' <<<"$issue")

grep -qx 'ready-for-agent' <<<"$labels" || exit 0
grep -q '^epic:' <<<"$labels" && exit 0

own=$(jq '(.author.login // "") as $author | $author != "" and ($author == "app/github-actions" or $author == ((.url // "") | split("/")[3]))' <<<"$issue")

# render: the text in the JSON string on stdin, as the JSON string of its HTML.
# The blank lines let GitHub read a link definition right below a field as one,
# and a rule right above the footer as a rule, not as a heading's underline.
render() {
  local request html
  request=$(jq '
    gsub("\\r\\n?"; "\n")
    | gsub("(?m)^(?=[ \\t>]*\\[[^\\]\\n]+\\]:)"; "\n")
    | gsub("(?m)^(?=[ ]{0,3}-{3,}[ \\t]*\\n\\s*[^\\p{L}\\p{N}\\n]*Generated with \\[?Claude Code)"; "\n")
    | {text: ., mode: "gfm"}')
  if ! html=$(gh api markdown --input - <<<"$request"); then
    echo 'GitHub did not render the text' >&2
    exit 2
  fi
  jq -Rs . <<<"$html"
}

# lines: the HTML as its visible lines, a heading always as one. Each has its
# text, the level of its heading, whether it ends a field without one (a rule, a
# code block, the footer), whether it is quoted (or in a table), whether it is
# nested in a list or table, and its block: a paragraph, or a whole list or table.
# In a text, \u0001 opens bold and \u0003 italics, \u0002 closes either, and a
# link's address stands between \u0004 and \u0005.
reader='
  def lines:
    def close: .open = false | if .nested == 0 then .block += 1 else . end;
    def line($more):
      .lines += [{text: "", level: 0, ends: false, quoted: (.quotes > 0), nested: (.nested > 0), block: .block} + $more] | .open = true;
    def put($text): (if .open then . else line({}) end) | .lines[-1].text += $text;
    def shown:
      gsub("[\\x01-\\x08\\x{115F}\\x{1160}\\x{3164}\\x{FFA0}]"; "") | gsub("\\s+"; " ")
      | gsub("&lt;!--.*?--&gt;"; "") | gsub("!\\[[^\\]]*\\](?:\\[[^\\]]*\\])?"; "")
      | gsub("&lt;"; "<") | gsub("&gt;"; ">") | gsub("&quot;"; "\"") | gsub("&#39;"; "\u0027") | gsub("&nbsp;"; " ") | gsub("&amp;"; "&");
    reduce scan("<(?:\"[^\"]*\"|[^>\"])*>|[^<]+") as $token
      ({lines: [], open: false, block: 0, quotes: 0, nested: 0, skip: null, href: null, linked: false};
        ($token | if startswith("<") then ascii_downcase | capture("^<(?<end>/?)(?<name>[a-z0-9-]*)") | .end + .name else null end) as $tag
        | if .skip then (if $tag == .skip then .skip = null else . end)
          elif $tag == null then
            ($token | shown) as $text
            | if .open or ($text | test("\\S")) then put($text) | .linked = (.linked or ($text | test("[\\p{L}\\p{N}]"))) else . end
          elif $tag == "pre" then close | line({ends: true}) | close | .skip = "/pre"
          elif $tag == "p" and ($token | contains("markdown-alert-title")) then close | .skip = "/p"
          elif $tag == "hr" then close | line({ends: true}) | close
          elif $tag == "br" then if .open and .lines[-1].level > 0 then put(" ") else line({}) end
          elif $tag | test("^h[1-6]$") then close | line({level: ($tag[1:] | tonumber)})
          elif $tag == "p" or $tag == "li" then close | line({})
          elif $tag == "blockquote" then close | .quotes += 1
          elif $tag == "/blockquote" then .quotes -= 1 | close
          elif $tag == "table" then close | .nested += 1 | .quotes += 1
          elif $tag == "/table" then .nested -= 1 | .quotes -= 1 | close
          elif $tag | IN("ul", "ol") then close | .nested += 1
          elif $tag | IN("/ul", "/ol") then .nested -= 1 | close
          elif $tag | test("^/?(?:h[1-6]|p|li|div|section|details|summary|t[rdh]|d[ltd])$") then close
          elif $tag | IN("strong", "b") then put("\u0001")
          elif $tag | IN("em", "i") then put("\u0003")
          elif $tag | IN("/strong", "/b", "/em", "/i") then put("\u0002")
          elif $tag == "a" then .linked = false | .href = ([$token | capture("\\shref=\"(?<to>[^\"]*)\"").to] | first)
          elif $tag == "/a" then (if .linked and .href then put("\u0004\(.href)\u0005") else . end) | .href = null
          else . end)
    | .lines
    # The footer, and a fence GitHub shows as text.
    | map(if .text | test("^[^\\p{L}\\p{N}]*Generated with[^\\p{L}\\p{N}]*Claude Code|^\\s*(?:```|~~~)") then .ends = true | .text = "" else . end);

  def opens_section: .level == 2 and (.quoted or .nested | not);
  def heading: .text | gsub("[\u0001-\u0003]"; "") | gsub("^\\s+|\\s+$"; "");
  def is_brief: any(.[]; opens_section and (heading | test("^agent brief\\b"; "i")));
  def other_brief: [.[] | select(.level > 0 and (.quoted or .nested | not)) | heading | select(test("\\bagent brief\\b"; "i"))][0] // empty;
'

# The rendered texts that count, as one JSON string a line.
texts=''
if [ "$own" = true ] && jq -e '.body // "" | test("\\S")' <<<"$issue" >/dev/null; then
  texts=$(jq '.body' <<<"$issue" | render)
fi
while IFS= read -r comment; do
  [ -n "$comment" ] || continue
  html=$(render <<<"$comment")
  if jq -e "$reader"'lines | is_brief' <<<"$html" >/dev/null; then
    texts+=$'\n'"$html"
    break
  fi
  if other=$(jq -er "$reader"'lines | other_brief' <<<"$html"); then
    printf 'Agent brief: a newer comment names one in the heading "%s"; a brief starts with "## Agent Brief"\n' "$other"
    exit 1
  fi
done <<<"$(jq -c '[.comments[]? | select(.authorAssociation == "OWNER") | .body // "" | select(test("agent[\\W_]+brief"; "i"))] | reverse[]' <<<"$issue")"

missing=$(jq -rn --argjson own "$own" "$reader"'
  def brief_field: test("^[^\\p{L}\\p{N}]*\u0001(?:category|summary|current behavior|desired behavior|key interfaces|acceptance criteria|out of scope|first caller|design|decision):?\\s*\u0002"; "i");
  # A label in bold or italics, or in asterisks GitHub shows as such.
  def labelled:
    test("^[^\\p{L}\\p{N}]*[\u0001\u0003](?:[^\u0001-\u0003]|[\u0001\u0003][^\u0001-\u0003]*\u0002)*(?::\\s*\u0002|\u0002\\s*:)")
    or test("^[^\\p{L}\\p{N}]*(?<e>[*_]{1,3})[^*_]*:\\s*\\k<e>");
  def ends_field: .level > 0 or .ends or (.text | labelled or brief_field);

  # A field reads its own line and block, and a list or table directly below them.
  def take($line):
    if .in == "section" then
      if ($line.level | . == 1 or . == 2) or ($line.text | brief_field) then .in = null
      elif $line.level > 0 then .
      else .found += [$line.text] end
    elif .in == "field" then
      if ($line | ends_field) or (.block != null and .block != $line.block and (.listed or ($line.nested | not))) then .in = null
      else .block = $line.block | .listed = $line.nested | .found += [$line.text] end
    else . end;

  # The lines of every `## <name>` section and `**<name>:**` field of a text.
  def part($name):
    "^\\s*\($name):?\\s*$" as $section
    | "^\\s*\u0001\($name):?\\s*\u0002:?" as $field
    | reduce .[] as $line ({in: null, found: []};
        if ($line | opens_section) and ($line.text | test($section; "i")) then .in = "section"
        elif $line.level == 0 and ($line.quoted | not) and ($line.text | test($field; "i")) then
          ($line | .text |= sub($field; ""; "i")) as $rest
          | .in = "field" | .block = null | .listed = false
          | if $rest.text | test("\\S") then take($rest) else . end
        else take($line) end)
    | .found;

  def without_addresses: gsub("\u0004[^\u0005]*\u0005"; "");
  def filled: any(.[]; without_addresses | sub("^\\s*(?:\\[[ xX]\\]|[0-9]+[.)])(?=\\s|$)"; "") | test("[\\p{L}\\p{N}]"));

  def form($name):
    "a \"**\($name):**\" field with text on its line or in the paragraph or list directly below it, before any labelled line, or a \"## \($name)\" section with text";

  [inputs | lines] as $texts
  | def all($name): [$texts[] | part($name)[]];
  all("Design") as $design
  | [
      (if $own or (all("Desired behavior") | filled) then empty else "Requirement: " + form("Desired behavior") end),
      (if all("First caller") | filled then empty else "First caller: " + form("First caller") end),
      (if any($design[]; test("(?:^|[^\\p{L}\\p{N}])not needed because\\s+\\S+\\s+\\S|#issuecomment-[0-9]+|docs/adr/[0-9]{4}-"; "i"))
        or (any($design[]; without_addresses | test("(?:^|[^\\p{L}\\p{N}])decision(?:[^\\p{L}\\p{N}]|$)"; "i")) and (all("Decision") | filled))
      then empty
      else "Design: " + form("Design") + ": a link to the approved design note (an #issuecomment link) or an ADR, the name of the \"Decision\" field or section, itself with text, that settles it, or \"not needed because <reason>\"" end)
    ]
  | .[] + (if $own then "" else ", in the newest \"## Agent Brief\" comment by the repository owner\u0027s account, as another account opened the issue" end)
' <<<"$texts")

if [ -n "$missing" ]; then
  printf '%s\n' "$missing"
  exit 1
fi
