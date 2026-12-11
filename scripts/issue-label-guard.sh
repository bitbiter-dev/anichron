#!/usr/bin/env bash
# Claude Code PreToolUse hook (Bash), wired in .claude/settings.json.
#
# Blocks a `gh issue create` that does not carry exactly one state label
# (scripts/state-labels.sh) or `idea`, and names the rule that says which one
# (.claude/docs/design-process.md, "What every issue carries"). Reads the
# labels from `--label x`, `--label=x`, `-l x` and comma lists. Only a command
# that starts a segment (split at newlines, `&&`, `||`, `;` and `|`) counts, so
# a search or a heredoc line naming the command passes.
#
# Exit 0: allowed, or input it cannot read. Exit 2: blocked, the reason on stderr.
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

input=$(cat)
[ "$(jq -r '.tool_name // empty' <<<"$input" 2>/dev/null)" = Bash ] || exit 0
command=$(jq -r '.tool_input.command // empty' <<<"$input")
command=${command//&&/$'\n'}
command=${command//||/$'\n'}
command=${command//[;|]/$'\n'}

states=$("$here/state-labels.sh") || exit 0

while IFS= read -r segment; do
  read -ra words <<<"$segment"
  [ "${#words[@]}" -ge 3 ] && [ "${words[0]}" = gh ] && [ "${words[1]}" = issue ] && [ "${words[2]}" = create ] || continue
  labels=()
  i=3
  while [ "$i" -lt "${#words[@]}" ]; do
    word=${words[$i]}
    case "$word" in
      --label|-l) value=${words[$((i + 1))]:-}; i=$((i + 2)) ;;
      --label=*) value=${word#--label=}; i=$((i + 1)) ;;
      *) i=$((i + 1)); continue ;;
    esac
    value=${value//[\"\']/}
    IFS=, read -ra parts <<<"$value"
    labels+=("${parts[@]}")
  done
  found=0
  idea=false
  for label in "${labels[@]}"; do
    [ "$label" = idea ] && idea=true
    grep -qxF -- "$label" <<<"$states" && found=$((found + 1))
  done
  if ! $idea && [ "$found" -ne 1 ]; then
    {
      echo "gh issue create needs exactly one state label ($(paste -sd, - <<<"$states" | sed 's/,/, /g')), or idea; it has $found."
      echo 'Which one: .claude/docs/design-process.md, "What every issue carries".'
    } >&2
    exit 2
  fi
done <<<"$command"
exit 0
