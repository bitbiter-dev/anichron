#!/usr/bin/env bash
# Claude Code PreToolUse hook (Bash), wired in .claude/settings.json.
#
# Blocks a direct call of a check that scripts/verification.json lists, and
# names the scripts/verify.sh command that replaces it, of the checkout the call
# judges: that of the --dir, --project, --solution, script or file it names,
# else the directory it runs in. Silent when that is no checkout or one without
# scripts/verify.sh.
#
# Reads the command as the shell does (scripts/command-words.sh), without
# heredoc bodies: through `NAME=value`, env, time, timeout, nice, nohup, exec,
# xargs, shell keywords and `bash -c`, and through pnpm, npx and node_modules/.bin. A search,
# a quoted text, --help and --version pass.
#
# It cannot see into a script an agent writes and runs, nor into backticks, and
# reads a comment as commands. That is a limit, not a way around it: such a
# script calls scripts/verify.sh too.
#
# Exit 0: allowed, or input it cannot read. Exit 2: blocked, the reason on stderr.
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=command-words.sh
source "$here/command-words.sh"

input=$(cat)
[ "$(jq -r '.tool_name // empty' <<<"$input" 2>/dev/null)" = Bash ] || exit 0
command=$(jq -r '.tool_input.command // empty' <<<"$input")
dir=$(jq -r '.cwd // empty' <<<"$input")
dir=${dir:-$PWD}

# calls_of <table>: `<check><TAB><call>` per listed call, the longest call first.
calls_of() {
  jq -r '.checks[] | .name as $name | .calls[] | join(" ") | [length, $name, .] | @tsv' "$1" 2>/dev/null | sort -rn | cut -f2-
}

# check_for <calls> <line>...: the check whose call starts one of the lines.
check_for() {
  local calls=$1 name call line
  shift
  while IFS=$'\t' read -r name call; do
    for line in "$@"; do
      # shellcheck disable=SC2053
      if [[ "$line" == $call || "$line" == $call\ * ]]; then echo "$name"; return 0; fi
    done
  done <<<"$calls"
  return 1
}

# checkout_of <path>: the top level of the checkout the path lies in.
checkout_of() {
  local at=$1
  [ -d "$at" ] || at=$(dirname "$at")
  git -C "$at" rev-parse --show-toplevel 2>/dev/null
}

absolute() { case "$1" in /*) echo "$1" ;; *) echo "$dir/$1" ;; esac; }

without_heredocs() {
  awk '
    end != "" { line = $0; if (tabs) sub(/^\t+/, "", line); if (line == end) end = ""; next }
    {
      print
      rest = $0; gsub(/<<</, "", rest)
      if (match(rest, /<<-?[ \t]*[\\"\047]?[A-Za-z_][A-Za-z0-9_]*/)) {
        end = substr(rest, RSTART, RLENGTH)
        tabs = end ~ /^<<-/
        sub(/^<<-?[ \t]*[\\"\047]?/, "", end)
      }
    }' <<<"$1"
}

known=$(calls_of "$here/verification.json")

guard() {
  local words=("$@") judged='' fix='' i word first lines root name verify

  while [ "${#words[@]}" -gt 0 ]; do
    case "${words[0]}" in
      [A-Za-z_]*=*|if|then|elif|else|while|until|do|'!'|'{'|time|nohup|exec|command|-p) words=("${words[@]:1}") ;;
      env|timeout|nice|xargs)
        first=${words[0]}
        words=("${words[@]:1}")
        while [[ "${words[0]:-}" == -* ]]; do
          case "${words[0]}" in -u|-C|-k|-s|-n|-P|-I|-L|-d|-a|-E|--unset|--kill-after|--signal) words=("${words[@]:1}") ;; esac
          words=("${words[@]:1}")
        done
        [ "$first" = timeout ] && words=("${words[@]:1}") ;;
      *) break ;;
    esac
  done
  [ "${#words[@]}" -gt 0 ] || return 0

  case "${words[0]##*/}" in
    cd)
      [ -n "${words[1]:-}" ] && dir=$(cd "$(absolute "${words[1]}")" 2>/dev/null && pwd || absolute "${words[1]}")
      return 0 ;;
    bash|sh|zsh)
      i=1
      while [[ "${words[$i]:-}" == -* ]]; do
        case "${words[$i]}" in
          -*c) each_command "$(without_heredocs "${words[$((i + 1))]:-}")" guard; return 0 ;;
          -*o) i=$((i + 2)) ;;
          *) i=$((i + 1)) ;;
        esac
      done
      words=("${words[@]:$i}") ;;
  esac
  [ "${#words[@]}" -gt 0 ] || return 0

  lines=()
  case "${words[0]}" in
    pnpm)
      words=("${words[@]:1}")
      while [[ "${words[0]:-}" == -* ]]; do
        case "${words[0]}" in
          --dir=*) judged=$(absolute "${words[0]#--dir=}") ;;
          --dir|-C) judged=$(absolute "${words[1]:-}"); words=("${words[@]:1}") ;;
        esac
        words=("${words[@]:1}")
      done
      case "${words[0]:-}" in
        exec)
          words=("${words[@]:1}")
          while [[ "${words[0]:-}" == -* ]]; do words=("${words[@]:1}"); done ;;
        run)
          words=("${words[@]:1}")
          while [[ "${words[0]:-}" == -* ]]; do words=("${words[@]:1}"); done
          lines+=("pnpm ${words[*]}") ;;
        *) lines+=("pnpm ${words[*]}") ;;
      esac ;;
    dotnet)
      if [ "${words[*]:1:2}" = 'tool run' ]; then words=("${words[@]:3}"); fi ;;
    npx)
      words=("${words[@]:1}")
      while [[ "${words[0]:-}" == -* ]]; do words=("${words[@]:1}"); done ;;
    */node_modules/.bin/*|node_modules/.bin/*) words[0]=${words[0]##*/} ;;
    *.sh)
      word=$(absolute "${words[0]}")
      word=$(cd "$(dirname "$word")" 2>/dev/null && pwd)/${word##*/}
      root=$(checkout_of "$word") || return 0
      judged=$root
      words[0]="$(basename "$(dirname "$word")")/${word##*/}" ;;
    /*) words[0]=${words[0]##*/} ;;
  esac
  [ "${#words[@]}" -gt 0 ] || return 0
  lines+=("${words[*]}")
  check_for "$known" "${lines[@]}" >/dev/null || return 0

  for ((i = 0; i < ${#words[@]}; i++)); do
    word=${words[$i]}
    case "$word" in
      --help|-h|--version) return 0 ;;
      --fix|--write|format:fix) fix=' --fix' ;;
      --project=*|--solution=*|--file=*) word=${word#*=} ;;
    esac
    if [ "$i" -gt 0 ] && [ -z "$judged" ] && [ -e "$(absolute "$word")" ]; then judged=$(absolute "$word"); fi
  done
  [[ "${words[*]}" == 'dotnet format'* && "${words[*]}" != *--verify-no-changes* ]] && fix=' --fix'

  root=$(checkout_of "${judged:-$dir}") || return 0
  [ -f "$root/scripts/verify.sh" ] || return 0
  name=$(check_for "$(calls_of "$root/scripts/verification.json")" "${lines[@]}") || return 0
  verify=$root/scripts/verify.sh
  [ "$dir" = "$root" ] && verify=scripts/verify.sh
  {
    echo "Not directly: \`${lines[0]}\`. Run $verify $name$fix [<target>...] [-- <flag>...], which gives it its slot on this machine."
    echo "Everything the change needs: $verify. Targets and flags: $verify --help."
  } >&2
  exit 2
}

each_command "$(without_heredocs "$command")" guard
exit 0
