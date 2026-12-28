#!/usr/bin/env bash
# Claude Code PreToolUse hook (Bash), wired in .claude/settings.json.
#
# Blocks a direct call of a check that scripts/verification.json lists, and
# names the scripts/verify.sh command that replaces it, of the checkout the call
# judges: that of the --dir, --project, --solution, script or file it names,
# else the directory it runs in. A path it writes to or reads its settings from
# names none. Silent when that is no checkout or one without scripts/verify.sh.
#
# Reads the command as the shell does (scripts/command-words.sh): through
# `NAME=value`, env, time, timeout, nice, nohup, exec, xargs, eval, shell
# keywords and `bash -c`, and through pnpm, npm, npx and node_modules/.bin. A
# `cd` counts in the subshell it runs in; one to a directory it cannot work out
# counts for nothing. A search, a quoted text, --help and --version pass.
#
# It cannot see:
# - into a script an agent writes and runs, or feeds to a shell in a heredoc;
# - into backticks, or a substitution in a heredoc;
# - what a variable holds: `bash "$test"` in a loop over the script tests;
# - `dotnet run` in a test project's own directory, or a test project's built
#   program;
# - a wrapper or a package runner not named above.
# That is a limit, not a way around it: such a script calls scripts/verify.sh too.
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

# load <table>: calls, the listed calls with the longest first, and with the same
# index the check each belongs to (names) and what it takes as targets (targets).
# tools holds the calls' first words.
declare -A tools
load() {
  local name takes call
  names=() targets=() calls=() tools=()
  while IFS=$'\t' read -r name takes call; do
    names+=("$name") targets+=("$takes") calls+=("$call") tools[${call%% *}]=1
  done < <(jq -r '.checks[] | . as $check | .calls[] | join(" ") | [length, $check.name, $check.targets // "none", .] | @tsv' "$1" 2>/dev/null | sort -rn | cut -f2-)
}

# find_call <line>...: sets found to the index of the call that starts one of the
# lines. A `*` in a call's first word stays within the line's first word.
find_call() {
  local line rest known=false
  for line in "$@"; do
    line=${line%% *}
    if [[ "$line" == *.sh || -n "${tools[${line:--}]:-}" ]]; then known=true; fi
  done
  $known || return 1
  for found in "${!calls[@]}"; do
    for line in "$@"; do
      # shellcheck disable=SC2053
      [[ "${line%% *}" == ${calls[$found]%% *} ]] || continue
      rest=${calls[$found]#"${calls[$found]%% *}"}
      line=${line#"${line%% *}"}
      # shellcheck disable=SC2053
      if [[ "$line" == $rest || "$line" == $rest\ * ]]; then return 0; fi
    done
  done
  return 1
}

# names_a_tool <command>: whether it holds the name of anything the table lists.
names_a_tool() {
  local first parts=npm
  for first in "${!tools[@]}"; do parts+=$'\n'${first##*[/*]}; done
  grep -qF -- "$parts" <<<"$1"
}

# checkout_of <path>: the top level of the checkout the path lies in.
checkout_of() {
  local at=$1
  [ -d "$at" ] || at=$(dirname "$at")
  git -C "$at" rev-parse --show-toplevel 2>/dev/null
}

# resolve <path>: sets path to it, absolute, with a leading ~ or $HOME filled in.
resolve() {
  path=$1
  case "$path" in
    \~|\~/*) path=$HOME${path#\~} ;;
    '$HOME'|'$HOME/'*) path=$HOME${path#'$HOME'} ;;
    '${HOME}'|'${HOME}/'*) path=$HOME${path#'${HOME}'} ;;
  esac
  case "$path" in /*) ;; *) path=$dir/$path ;; esac
}

# The directory each subshell is in, and the one it was in before its last cd.
declare -A dirs=([0]=$dir) left=()

# enter_subshell: sets dir to the directory of the subshell the command runs in,
# which starts where the shell around it is.
enter_subshell() {
  local at=$subshell
  while [ -z "${dirs[$at]:-}" ]; do at=${at%.*}; done
  dir=${dirs[$at]}
  dirs[$subshell]=$dir
}

# change_dir <cd's argument>...
change_dir() {
  local path to
  while [[ "${1:-}" == -?* ]]; do shift; done
  if [ "${1:-}" = - ]; then path=${left[$subshell]:-$dir}; else resolve "${1:-$HOME}"; fi
  to=$(cd "$path" 2>/dev/null && pwd) || return 0
  left[$subshell]=$dir
  dirs[$subshell]=$to
}

# guard_text <command>: guards a command given as text, in a shell of its own.
guard_text() {
  (
    dirs=([0]=$dir) left=()
    each_command "$1" guard
  ) || exit
}

guard() {
  local words=("$@") judged='' fix='' elsewhere=false accepts='' i word first lines=() root path runner folder verify found

  enter_subshell
  while [ "${#words[@]}" -gt 0 ]; do
    case "${words[0]}" in
      [A-Za-z_]*=*|if|then|elif|else|while|until|do|'!'|'{'|time|nohup|exec|command|-p) words=("${words[@]:1}") ;;
      env|timeout|gtimeout|nice|xargs)
        first=${words[0]}
        words=("${words[@]:1}")
        while [[ "${words[0]:-}" == -* ]]; do
          case "${words[0]}" in -u|-C|-k|-s|-n|-P|-I|-L|-d|-a|-E|--unset|--kill-after|--signal) words=("${words[@]:1}") ;; esac
          words=("${words[@]:1}")
        done
        [[ "$first" == *timeout ]] && words=("${words[@]:1}") ;;
      *.sh) break ;;
      /*|*/node_modules/.bin/*|node_modules/.bin/*) words[0]=${words[0]##*/} ;;
      *) break ;;
    esac
  done
  [ "${#words[@]}" -gt 0 ] || return 0

  case "${words[0]}" in
    cd) change_dir "${words[@]:1}"; return 0 ;;
    eval) guard_text "${words[*]:1}"; return 0 ;;
    bash|sh|zsh)
      i=1
      while [[ "${words[$i]:-}" == -* ]]; do
        case "${words[$i]}" in
          -*c) guard_text "${words[$((i + 1))]:-}"; return 0 ;;
          -*o) i=$((i + 2)) ;;
          *) i=$((i + 1)) ;;
        esac
      done
      words=("${words[@]:$i}") ;;
  esac
  [ "${#words[@]}" -gt 0 ] || return 0

  case "${words[0]}" in
    pnpm|npm)
      runner=${words[0]}
      words=("${words[@]:1}")
      while [[ "${words[0]:-}" == -* ]]; do
        case "$runner ${words[0]}" in
          'pnpm --dir='*|'npm --prefix='*) resolve "${words[0]#*=}"; judged=$path ;;
          'pnpm --dir'|'npm --prefix'|*' -C') resolve "${words[1]:-}"; judged=$path; words=("${words[@]:1}") ;;
          'pnpm --filter'|'pnpm --filter-prod'|'pnpm -F'|'pnpm --reporter'|'npm -w'|'npm --workspace'|*' --loglevel') words=("${words[@]:1}") ;;
        esac
        words=("${words[@]:1}")
      done
      case "${words[0]:-}" in
        exec|x|dlx)
          words=("${words[@]:1}")
          while [[ "${words[0]:-}" == -* ]]; do words=("${words[@]:1}"); done ;;
        *)
          case "${words[0]:-}" in
            run|run-script|rum|urn)
              words=("${words[@]:1}")
              while [[ "${words[0]:-}" == -* ]]; do words=("${words[@]:1}"); done ;;
            t|tst) words[0]='test' ;;
          esac
          lines+=("pnpm ${words[*]}") ;;
      esac ;;
    dotnet)
      if [ "${words[*]:1:2}" = 'tool run' ]; then words=("${words[@]:3}"); fi ;;
    npx)
      words=("${words[@]:1}")
      while [[ "${words[0]:-}" == -* ]]; do
        case "${words[0]}" in -p|--package) words=("${words[@]:1}") ;; esac
        words=("${words[@]:1}")
      done ;;
    *.sh)
      resolve "${words[0]}"
      folder=$(cd "${path%/*}" 2>/dev/null && pwd) || folder=${path%/*}
      judged=$folder/${path##*/}
      words[0]=${folder##*/}/${path##*/} ;;
  esac
  [ "${#words[@]}" -gt 0 ] || return 0
  lines+=("${words[*]}")
  find_call "${lines[@]}" || return 0

  # A directory that is not there was named by something the hook cannot read.
  [ -z "$judged" ] || [ -d "$judged" ] || [ -d "${judged%/*}" ] || judged=''
  for ((i = 0; i < ${#words[@]}; i++)); do
    word=${words[$i]}
    case "$word" in
      --help|-h|--version) return 0 ;;
      --fix|--write|format:fix) fix=' --fix' ;;
      -o|--output|--output-file|--outputFile|--outDir|--artifacts-path|--results-directory|--config|--configfile|--config-file|--cache-location|--ignore-path)
        i=$((i + 1)); continue ;;
      --project=*|--solution=*|--file=*|--prefix=*) word=${word#*=} ;;
    esac
    [ "$i" -gt 0 ] && [ -z "$judged" ] || continue
    resolve "$word"
    [ -e "$path" ] || continue
    if root=$(checkout_of "$path") && [ -f "$root/scripts/verify.sh" ]; then judged=$path; else elsewhere=true; fi
  done
  [[ "${words[*]}" == 'dotnet format'* && "${words[*]}" != *--verify-no-changes* ]] && fix=' --fix'

  [ -z "$judged" ] && $elsewhere && return 0
  root=$(checkout_of "${judged:-$dir}") || return 0
  [ -f "$root/scripts/verify.sh" ] || return 0
  load "$root/scripts/verification.json"
  find_call "${lines[@]}" || return 0
  verify=$root/scripts/verify.sh
  [ "$dir" = "$root" ] && verify=scripts/verify.sh
  [ "${targets[$found]}" = none ] || accepts=' [<target>...]'
  {
    echo "Not directly: \`${lines[0]}\`. Run $verify ${names[$found]}$fix$accepts [-- <flag>...], which gives it its slot on this machine."
    echo "Everything the change needs: $verify. Targets and flags: $verify --help."
  } >&2
  exit 2
}

load "$here/verification.json"
names_a_tool "$command" || exit 0
each_command "$command" guard
exit 0
