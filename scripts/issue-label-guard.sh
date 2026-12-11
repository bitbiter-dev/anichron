#!/usr/bin/env bash
# Claude Code PreToolUse hook (Bash), wired in .claude/settings.json.
#
# Blocks a `gh issue create` (or `gh issue new`) that does not carry exactly
# one state label (scripts/state-labels.sh), or `idea` or a `wayfinder:*` label
# without one, and names where
# the choice is ruled. Reads the labels from `--label x`, `--label=x`, `-l x`
# and comma lists. The command is split into words and commands the way the
# shell quotes them (separators: newline, `;`, `|`, `&`, parentheses; a
# backslash before a newline continues the line), and only a command whose
# first words, after any `NAME=value`, are `gh issue create` counts. A search,
# a quoted argument or a heredoc line naming the command passes.
#
# Exit 0: allowed, or input it cannot read. Exit 2: blocked, the reason on stderr.
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

input=$(cat)
[ "$(jq -r '.tool_name // empty' <<<"$input" 2>/dev/null)" = Bash ] || exit 0
command=$(jq -r '.tool_input.command // empty' <<<"$input")
[[ "$command" == *gh*issue* ]] || exit 0

states=$("$here/state-labels.sh") || exit 0

check() {
  local words=("$@") i=0 value label found=0 idea=false
  while [ "$i" -lt "${#words[@]}" ] && [[ "${words[$i]}" =~ ^[A-Za-z_][A-Za-z0-9_]*= ]]; do i=$((i + 1)); done
  [ "${words[$i]:-}" = gh ] && [ "${words[$((i + 1))]:-}" = issue ] || return 0
  case "${words[$((i + 2))]:-}" in create|new) ;; *) return 0 ;; esac
  declare -A labels=()
  i=$((i + 3))
  while [ "$i" -lt "${#words[@]}" ]; do
    case "${words[$i]}" in
      --label|-l) value=${words[$((i + 1))]:-}; i=$((i + 2)) ;;
      --label=*) value=${words[$i]#--label=}; i=$((i + 1)) ;;
      *) i=$((i + 1)); continue ;;
    esac
    IFS=, read -ra parts <<<"$value"
    for label in "${parts[@]}"; do [ -n "$label" ] && labels[$label]=1; done
  done
  for label in "${!labels[@]}"; do
    [[ "$label" == idea || "$label" == wayfinder:* ]] && idea=true
    grep -qxF -- "$label" <<<"$states" && found=$((found + 1))
  done
  if { $idea && [ "$found" -eq 0 ]; } || { ! $idea && [ "$found" -eq 1 ]; }; then return 0; fi
  {
    echo "gh issue create needs exactly one state label ($(paste -sd, - <<<"$states" | sed 's/,/, /g')), or idea or wayfinder:* without one; it has $found state label(s)$($idea && echo ' and idea or wayfinder:*')."
    echo 'Which one: .claude/docs/design-process.md, "States" and "What every issue carries".'
  } >&2
  exit 2
}

words=()
word=''
in_word=false
quote=''
length=${#command}
for ((at = 0; at < length; at++)); do
  c=${command:at:1}
  if [ -n "$quote" ]; then
    if [ "$c" = "$quote" ]; then quote=''
    elif [ "$quote" = '"' ] && [ "$c" = '\' ] && [[ "${command:at+1:1}" == [\"\\\$\`] ]]; then word+=${command:at+1:1}; at=$((at + 1))
    else word+=$c; fi
    continue
  fi
  case "$c" in
    \'|\") quote=$c; in_word=true ;;
    \\)
      if [ "${command:at+1:1}" = $'\n' ]; then at=$((at + 1))
      else word+=${command:at+1:1}; in_word=true; at=$((at + 1)); fi ;;
    ' '|$'\t')
      $in_word && words+=("$word"); word=''; in_word=false ;;
    $'\n'|';'|'|'|'&'|'('|')')
      $in_word && words+=("$word"); word=''; in_word=false
      [ "${#words[@]}" -gt 0 ] && check "${words[@]}"
      words=() ;;
    *) word+=$c; in_word=true ;;
  esac
done
$in_word && words+=("$word")
[ "${#words[@]}" -gt 0 ] && check "${words[@]}"
exit 0
