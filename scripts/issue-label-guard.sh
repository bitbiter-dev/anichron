#!/usr/bin/env bash
# Claude Code PreToolUse hook (Bash), wired in .claude/settings.json.
#
# Blocks a `gh issue create` (or `gh issue new`) that does not carry exactly
# one state label (scripts/state-labels.sh), or `idea` or a `wayfinder:*` label
# without one, and names where
# the choice is ruled. Reads the labels from `--label x`, `--label=x`, `-l x`,
# `-lx` and comma lists. The command is split into words and commands the way
# the shell quotes them (scripts/command-words.sh), and only a command whose
# first words, after any `NAME=value` and with flags such as `-R owner/repo`
# around `issue`, are `gh issue create` counts. A search, a quoted argument or a
# heredoc line naming the command passes.
#
# Exit 0: allowed, malformed hook input, or no state labels to check against. Exit 2:
# blocked, or the command could not be read; the reason on stderr.
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=command-words.sh
source "$here/command-words.sh" || exit 2

input=$(cat)
[ "$(jq -r '.tool_name // empty' <<<"$input" 2>/dev/null)" = Bash ] || exit 0
command=$(jq -r '.tool_input.command // empty' <<<"$input")
[[ "$command" == *gh*issue* ]] || exit 0

# skip_flags: moves check's index past the flags before a subcommand, -R and --repo with their value.
skip_flags() {
  while [[ "${words[$i]:-}" == -* ]]; do
    case "${words[$i]}" in -R|--repo) i=$((i + 2)) ;; *) i=$((i + 1)) ;; esac
  done
}

check() {
  local words=("$@") i=0 value label states found=0 idea=false
  while [ "$i" -lt "${#words[@]}" ] && [[ "${words[$i]}" =~ ^[A-Za-z_][A-Za-z0-9_]*= ]]; do i=$((i + 1)); done
  [ "${words[$i]:-}" = gh ] || return 0
  i=$((i + 1)); skip_flags
  [ "${words[$i]:-}" = issue ] || return 0
  i=$((i + 1)); skip_flags
  case "${words[$i]:-}" in create|new) ;; *) return 0 ;; esac
  states=$("$here/state-labels.sh") || return 0
  declare -A labels=()
  i=$((i + 1))
  while [ "$i" -lt "${#words[@]}" ]; do
    case "${words[$i]}" in
      --label|-l) value=${words[$((i + 1))]:-}; i=$((i + 2)) ;;
      --label=*) value=${words[$i]#--label=}; i=$((i + 1)) ;;
      -l?*) value=${words[$i]#-l}; value=${value#=}; i=$((i + 1)) ;;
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

each_command "$command" check || block_unread
exit 0
