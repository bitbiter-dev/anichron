#!/usr/bin/env bash
# Claude Code PreToolUse hook (Bash|Grep), wired in .claude/settings.json.
#
# When a search looks up the references of one C# symbol (grep/rg/git grep for
# a PascalCase identifier), adds a one-line hint pointing at
# `scripts/graph.sh affected|explain <Symbol>`. Silent for anything else, for a
# search that filters a pipe, for a symbol the graph does not know, and for a
# symbol already hinted in this session. Never blocks the tool call.
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=command-words.sh
source "$here/command-words.sh" 2>/dev/null || exit 0

# search_pattern <word>...: adds the pattern of a grep, rg or git grep that
# reads no pipe to candidates.
search_pattern() {
  local args=("$@") i=0 arg
  $piped && return 0
  case "${args[0]}" in
    grep|egrep|rg) i=1 ;;
    git) [ "${args[1]:-}" = grep ] && i=2 ;;
  esac
  [ "$i" -eq 0 ] && return 0
  while [ "$i" -lt "${#args[@]}" ]; do
    arg=${args[$i]}
    case "$arg" in
      -e|--regexp) candidates+=("${args[$((i + 1))]:-}"); return 0 ;;
      -A|-B|-C|-m|-g|-t|--glob|--type|--max-count) i=$((i + 2)) ;;
      -*) i=$((i + 1)) ;;
      *) candidates+=("$arg"); return 0 ;;
    esac
  done
}

input=$(cat)
tool=$(jq -r '.tool_name // empty' <<<"$input" 2>/dev/null) || exit 0
session=$(jq -r '.session_id // "none"' <<<"$input")
cwd=$(jq -r '.cwd // empty' <<<"$input")

candidates=()
case "$tool" in
  Grep)
    candidates+=("$(jq -r '.tool_input.pattern // empty' <<<"$input")")
    ;;
  Bash)
    each_command "$(jq -r '.tool_input.command // empty' <<<"$input")" search_pattern
    ;;
  *) exit 0 ;;
esac
[ "${#candidates[@]}" -eq 0 ] && exit 0

root=$(git -C "${cwd:-.}" rev-parse --show-toplevel 2>/dev/null) || exit 0
graph="$root/graphify-out/graph.json"
seen="${TMPDIR:-/tmp}/anichron-graph-hint-$session"

for raw in "${candidates[@]}"; do
  symbol=$(sed -E "s/^['\"]//; s/['\"]$//; s/\\\\[b<>]//g; s/^\\\\?\\.//; s/(\\\\?\\()$//" <<<"$raw")
  [[ "$symbol" =~ ^[A-Z][A-Za-z0-9_]*[a-z][A-Za-z0-9_]*$ ]] || continue
  [ "${#symbol}" -ge 4 ] || continue
  if [ -f "$graph" ] && ! grep -qE "\"label\": \"\\.?${symbol}(\\(\\))?\"" "$graph"; then
    continue
  fi
  grep -qxF "$symbol" "$seen" 2>/dev/null && continue
  echo "$symbol" >>"$seen"
  jq -n --arg s "$symbol" '{hookSpecificOutput: {hookEventName: "PreToolUse", additionalContext:
    "For the references of `\($s)`, `scripts/graph.sh affected \($s)` lists everything that calls, references or implements it (tests included, depth 2, file:line); `scripts/graph.sh explain \($s)` lists its direct callers and callees."}}'
  exit 0
done
exit 0
