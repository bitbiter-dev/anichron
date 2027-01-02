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
# keywords, `source`, `bash -c` with the arguments its text reads as `$1` and `$@`
# (and shifts), and `npx -c`, and through pnpm, npm, npx, pnpx, corepack and a
# tool's path. A `cd` counts in the subshell it runs in, and not beyond a pipeline
# or a list that `&` puts in the background, a group or a loop in one included. A
# directory named through a
# variable or a substitution, other than a leading $HOME, counts for nothing, and
# one that is not there yet belongs to the checkout around it. A search, a quoted
# text, --help, a tool's version flag and `bash -n` pass.
#
# It cannot see:
# - into a script an agent writes and runs, or feeds to a shell in a heredoc;
# - into backticks, or a substitution in a heredoc;
# - what a variable holds: `bash "$test"` in a loop over the script tests;
# - the arguments a shell gives itself with `set --`, or a function gets, that a
#   `shift` runs only on a condition, or the command `"$*"` gives `bash -c`;
# - `dotnet run` in a test project's own directory, or a test project's built
#   program;
# - a tool's own file that node runs: `node node_modules/vitest/vitest.mjs`;
# - that `&` puts a list in the background when the list ends in a subshell or a
#   `case`: `cd /tmp && (ls) & dotnet build`;
# - that a `case` is part of a pipeline;
# - that a long dotnet flag takes no value, but for those names_no_target lists:
#   the path after it counts as its value;
# - a wrapper or a package runner not named above.
# That is a limit, not a way around it: such a script calls scripts/verify.sh too.
#
# Claude Code lets a call through when the hook takes longer than its timeout in
# .claude/settings.json, so nothing here starts a process for each command, but
# for one that `bash -c` or eval runs.
#
# Exit 0: allowed, or input it cannot read. Exit 2: blocked, or bash is too old for
# the hook, the reason on stderr.
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=command-words.sh
source "$here/command-words.sh" || exit 2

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

# checkout_of <absolute path>: the top level of the checkout the path lies in, or
# would lie in once it is there.
checkout_of() {
  local at=$1
  while [ -n "$at" ] && [ ! -d "$at" ]; do at=${at%/*}; done
  at=${at:-/}
  git -C "$at" rev-parse --show-toplevel 2>/dev/null
}

# resolve <path>: sets path to it, absolute, with a leading ~ or $HOME filled in.
# Fails when another variable or a substitution is left in it.
resolve() {
  path=$1
  case "$path" in
    \~|\~/*) path=$HOME${path#\~} ;;
    '$HOME'|'$HOME/'*) path=$HOME${path#'$HOME'} ;;
    '${HOME}'|'${HOME}/'*) path=$HOME${path#'${HOME}'} ;;
  esac
  case "$path" in /*) ;; *) path=$dir/$path ;; esac
  [[ "${path#"$dir/"}" != *[\$\`]* ]]
}

# fold: drops the `.` and `..` of path, as the shell's own cd does.
fold() {
  local part rest=$path/
  path=''
  while [ -n "$rest" ]; do
    part=${rest%%/*} rest=${rest#*/}
    case "$part" in ''|.) ;; ..) path=${path%/*} ;; *) path+=/$part ;; esac
  done
  path=${path:-/}
}

# The directory each subshell is in, the one it was in before its last cd, and the
# one it was in when its current list of commands began.
declare -A dirs=([0]=$dir) previous_dirs=() list_dirs=([0]=$dir)

# enter_subshell: sets dir to the directory of the subshell the command runs in,
# which starts where the shell around it is.
enter_subshell() {
  local at=$subshell
  while [ -z "${dirs[$at]:-}" ]; do at=${at%.*}; done
  dir=${dirs[$at]}
  dirs[$subshell]=$dir
  : "${list_dirs[$subshell]:=$dir}"
}

# The groups, loops and conditions open in each subshell (depth), and for each, by
# subshell and depth: the directory it began in, the one its list began in, and
# whether it reads a pipe.
declare -A depth=() group_dirs=() group_lists=() group_piped=()

# open_groups <word>...: remembers where the shell is for each group, loop or
# condition the command starts with.
open_groups() {
  local at
  while [ $# -gt 0 ]; do
    case "$1" in
      then|do|else|elif|'!'|time) ;;
      function) shift ;;
      '{'|if|while|until|for|select)
        depth[$subshell]=$((${depth[$subshell]:-0} + 1))
        at=$subshell,${depth[$subshell]}
        group_dirs[$at]=$dir group_lists[$at]=${list_dirs[$subshell]} group_piped[$at]=$piped
        list_dirs[$subshell]=$dir ;;
      *) return 0 ;;
    esac
    shift
  done
}

# close_groups <word>...: goes back to the list around each one the command ends, and
# undoes the cds of one that is part of a pipeline.
close_groups() {
  local at
  while [[ "${1:-}" == @('}'|fi|done) && "${depth[$subshell]:-0}" -gt 0 ]]; do
    at=$subshell,${depth[$subshell]}
    depth[$subshell]=$((${depth[$subshell]} - 1))
    list_dirs[$subshell]=${group_lists[$at]}
    if $detached || ${group_piped[$at]}; then dirs[$subshell]=${group_dirs[$at]}; fi
    shift
  done
}

# end_list: undoes the cds of a list that ran in the background.
end_list() {
  case "$operator" in
    '&') dirs[$subshell]=${list_dirs[$subshell]} ;;
    ';') list_dirs[$subshell]=${dirs[$subshell]} ;;
  esac
}

# change_dir <cd's argument>...
change_dir() {
  local path
  $detached && return 0
  while [[ "${1:-}" == -?* ]]; do shift; done
  if [ "${1:-}" = - ]; then path=${previous_dirs[$subshell]:-$dir}; else resolve "${1:-$HOME}" || return 0; fi
  fold
  previous_dirs[$subshell]=$dir
  dirs[$subshell]=$path
}

# The name and the arguments of the shell the commands run in, as far as known.
positional=()

# expand <word>...: sets expanded to the words, each that is one of the shell's
# arguments, or all of them, replaced by what it stands for. One without a known
# value stays as it is.
expand() {
  local word from count
  expanded=()
  for word in "$@"; do
    from='' count=${#positional[@]}
    case "$word" in
      '$@'|'${@}'|'$*'|'${*}') from=1 ;;
      '$'[0-9]|'${'[0-9]'}') from=${word//[!0-9]/} count=1 ;;
      '${@:'[1-9]'}'|'${*:'[1-9]'}') from=${word//[!0-9]/} ;;
    esac
    if [ -n "$from" ] && [ "$from" -lt "${#positional[@]}" ]; then expanded+=("${positional[@]:from:count}"); else expanded+=("$word"); fi
  done
}

# shift_arguments [<n>]
shift_arguments() {
  [[ "${1:-1}" =~ ^[0-9]+$ ]] || return 0
  positional=("${positional[@]:0:1}" "${positional[@]:1+10#${1:-1}}")
}

# guard_text <command> [<name> [<argument>...]]: guards a command given as text, in
# a shell of its own with the name and the arguments.
guard_text() {
  (
    positional=("${@:2}")
    dirs=([0]=$dir) previous_dirs=() list_dirs=([0]=$dir) depth=()
    each_command "$1" guard
  ) || exit
}

# skip_flags [<pattern>]: drops the flags words starts with, and the value after one
# that matches the pattern.
skip_flags() {
  while [[ "${words[0]:-}" == -* ]]; do
    # shellcheck disable=SC2053
    [[ "${words[0]}" == ${1:-} ]] && words=("${words[@]:1}")
    words=("${words[@]:1}")
  done
}

# The flags that take the next word as their value, those that name a directory
# apart. npm's come from its config definitions, pnpm's from `pnpm help`.
xargs_values='@(*([0rtopx])[adEIJLnPRSs]|-arg-file|-delimiter|-max-args|-max-chars|-max-procs|-process-slot-var)'
declare -A runner_values=(
  [npm]='@([Lmpw]|-_auth|-access|-allow-@(directory|file|git|remote|scripts)|-also|-audit-level|-auth-type|-before|-ca|-cache|-cache-@(max|min)|-cafile|-cert|-cidr|-cpu|-depth|-diff|-diff-@(dst-prefix|src-prefix|unified)|-editor|-expires|-fetch-*|-git|-globalconfig|-heading|-https-proxy|-include|-init[-.]*|-install-strategy|-key|-libc|-local-address|-location|-lockfile-version|-loglevel|-logs-*|-maxsockets|-message|-min-release-age*|-node-gyp|-node-options|-noproxy|-omit|-only|-os|-otp|-pack-destination|-package|-preid|-proxy|-registry|-replace-registry-host|-sbom-*|-scope|-script-shell|-shell|-tag|-tag-version-prefix|-umask|-user-agent|-userconfig|-viewer|-which|-workspace)'
  [pnpm]='@(F|-allow-build|-changed-files-ignore-pattern|-cpu|-env-file|-fetch-*|-filter|-filter-prod|-http-proxy|-https-proxy|-libc|-loglevel|-*-dir|-network-concurrency|-no-proxy|-node-linker|-npmrc-auth-file|-os|-package|-pnpr-server|-registry|-reporter|-test-pattern|-user-agent|-userconfig|-workspace-concurrency|-workspace-packages)'
)

# skip_runner_flags: the same for the flags of pnpm and npm, and sets judged to the
# directory one names, and called to the command npm's -c gives.
skip_runner_flags() {
  local named path
  while [[ "${words[0]:-}" == -* ]]; do
    named=''
    case "$runner ${words[0]}" in
      'pnpm --dir='*|'npm --prefix='*) named=${words[0]#*=} ;;
      'npm --call='*|'npm -c='*) called=${words[0]#*=} ;;
      'npm --call'|'npm -c') called=${words[1]:-}; words=("${words[@]:1}") ;;
      'pnpm --dir'|'npm --prefix'|*' -C') named=${words[1]:-}; words=("${words[@]:1}") ;;
      *)
        # shellcheck disable=SC2053
        [[ "${words[0]}" == -${runner_values[$runner]} ]] && words=("${words[@]:1}") ;;
    esac
    [ -n "$named" ] && resolve "$named" && judged=$path
    words=("${words[@]:1}")
  done
}

# names_no_target <tool> <flag>: whether the path after the flag is one the call
# writes to or reads its settings from.
names_no_target() {
  case "$1 $2" in
    dotnet\ *[=:]*|'dotnet --project'|'dotnet --solution'|'dotnet --include'|'dotnet --include-generated'|'dotnet --no-'*|'dotnet --nologo'|'dotnet --verify-no-changes') return 1 ;;
    'dotnet --force'|'dotnet --interactive'|'dotnet --self-contained'|'dotnet --sc'|'dotnet --use-current-runtime'|'dotnet --ucr'|'dotnet --disable-build-servers'|'dotnet --list-tests'|'dotnet --debug'|'dotnet --tl'|'dotnet --bl'|'dotnet --graph'|'dotnet --restore') return 1 ;;
    'dotnet -m'|'dotnet -'[!-]?*) return 1 ;;
    'dotnet -'*|*' -o'|*' --output'|*' --output-file'|*' --outputFile'|*' --outDir'|*' --config'|*' --cache-location'|*' --ignore-path'|*' --coverage.'*) return 0 ;;
    *) return 1 ;;
  esac
}

# compose_line <n>: sets line to the first n words, the files a docker compose
# command names, and its subcommand.
compose_line() {
  local i=$1
  line=${words[*]:0:$1}
  while [[ "${words[$i]:-}" == -* ]]; do
    case "${words[$i]}" in
      -f|--file) i=$((i + 1)); line+=" ${words[$i]:-}" ;;
      --file=*) line+=" ${words[$i]#*=}" ;;
      -f*) line+=" ${words[$i]#-f}" ;;
      -p|--project-name|--project-directory|--profile|--env-file|--ansi|--progress|--parallel) i=$((i + 1)) ;;
    esac
    i=$((i + 1))
  done
  line+=" ${words[$i]:-}"
}

# only_tells <tool> <flag>: whether the flag has the tool tell something and judge nothing.
only_tells() {
  case "$1 $2" in
    *' --help'|*' -h'|*' --version'|'actionlint -version'|'prettier --find-config-path') return 0 ;;
    'shellcheck -V'|'playwright -V'|'stryker -V'|'depcruise -V'|'tsc -v'|'eslint -v'|'prettier -v'|'vitest -v') return 0 ;;
    *) return 1 ;;
  esac
}

# guard <word>...: judges a command in the directory it runs in.
guard() {
  local expanded
  enter_subshell
  expand "$@"
  set -- "${expanded[@]}"
  open_groups "$@"
  judge "$@"
  close_groups "$@"
  end_list
}

judge() {
  local words=("$@") judged='' fix='' elsewhere=false accepts='' called='' lines=() line='' shown='' i word root path runner folder verify found

  while [ "${#words[@]}" -gt 0 ]; do
    case "${words[0]}" in
      [A-Za-z_]*=*|if|then|elif|else|while|until|do|'!'|'{'|nohup|command|-p|--|.|source|corepack) words=("${words[@]:1}") ;;
      function) words=("${words[@]:2}") ;;
      time) words=("${words[@]:1}"); skip_flags '@(-f|-o|--format|--output)' ;;
      exec) words=("${words[@]:1}"); skip_flags '-*([cl])a' ;;
      env)
        words=("${words[@]:1}")
        while [[ "${words[0]:-}" == -* ]]; do
          if [[ "${words[0]}" =~ ^(-[0iv]*S|--split-string(=|$))(.*)$ ]]; then guard_text "${BASH_REMATCH[3]} ${words[*]:1}"; return 0; fi
          [[ "${words[0]}" == @(-a|-C|-P|-u|--argv0|--chdir|--unset) ]] && words=("${words[@]:1}")
          words=("${words[@]:1}")
        done ;;
      nice) words=("${words[@]:1}"); skip_flags '@(-n|--adjustment)' ;;
      xargs) words=("${words[@]:1}"); skip_flags "-$xargs_values" ;;
      timeout|gtimeout) words=("${words[@]:1}"); skip_flags '@(-k|-s|--kill-after|--signal)'; words=("${words[@]:1}") ;;
      pnpm@*|npm@*) words[0]=${words[0]%%@*} ;;
      *.sh) break ;;
      */*) words[0]=${words[0]##*/} ;;
      *) break ;;
    esac
  done
  [ "${#words[@]}" -gt 0 ] || return 0

  case "${words[0]}" in
    cd) change_dir "${words[@]:1}"; return 0 ;;
    shift) shift_arguments "${words[@]:1}"; return 0 ;;
    eval) guard_text "${words[*]:1}" "${positional[@]}"; return 0 ;;
    bash|sh|zsh)
      i=1
      while [[ "${words[$i]:-}" == [-+]* ]]; do
        word=${words[$i]}
        i=$((i + 1))
        case "$word" in
          -|--) break ;;
          --rcfile|--init-file) i=$((i + 1)) ;;
          --*) ;;
          -*n*) return 0 ;;
          *)
            [[ "$word" == -*c* ]] && called=true
            [[ "$word" == *[oO]* ]] && i=$((i + 1)) ;;
        esac
      done
      if [ -n "$called" ]; then guard_text "${words[$i]:-}" "${words[@]:$((i + 1))}"; return 0; fi
      words=("${words[@]:$i}") ;;
  esac
  [ "${#words[@]}" -gt 0 ] || return 0

  case "${words[0]}" in
    npx) words=(npm exec "${words[@]:1}") ;;
    pnpx) words=(pnpm dlx "${words[@]:1}") ;;
  esac
  case "${words[0]}" in
    pnpm|npm)
      runner=${words[0]}
      words=("${words[@]:1}")
      skip_runner_flags
      case "${words[0]:-}" in
        exec|x|dlx)
          words=("${words[@]:1}")
          skip_runner_flags
          if [ -n "$called" ]; then
            dir=${judged:-$dir}
            guard_text "$called"
            return 0
          fi ;;
        *)
          case "${words[0]:-}" in
            run|run-script|rum|urn)
              words=("${words[@]:1}")
              skip_runner_flags ;;
            t|tst|it|cit|sit|install-test|install-ci-test|clean-install-test) words[0]='test' ;;
          esac
          shown="$runner ${words[*]}"
          lines+=("pnpm ${words[*]}") ;;
      esac ;;
    dotnet)
      if [ "${words[*]:1:2}" = 'tool run' ]; then words=("${words[@]:3}"); fi ;;
    docker) if [ "${words[1]:-}" = compose ]; then compose_line 2; fi ;;
    docker-compose) compose_line 1 ;;
    *.sh)
      if resolve "${words[0]}"; then judged=$path; fi
      folder=${path%/*}
      word=${path##*/} path=$folder
      fold
      words[0]=${path##*/}/$word ;;
  esac
  [ "${#words[@]}" -gt 0 ] || return 0
  shown=${shown:-${words[*]}}
  line=${line:-${words[*]}}
  [[ "$line" == 'dotnet run '* ]] && line=${line%% -- *}
  lines+=("$line")
  find_call "${lines[@]}" || return 0

  for ((i = 0; i < ${#words[@]}; i++)); do
    word=${words[$i]}
    only_tells "${words[0]}" "$word" && return 0
    case "$word" in
      --fix|--write|format:fix) fix=' --fix' ;;
      --project=*|--solution=*|--file=*|--prefix=*) word=${word#*=} ;;
    esac
    [ "$i" -gt 0 ] && [ -z "$judged" ] || continue
    names_no_target "${words[0]}" "${words[$((i - 1))]}" && continue
    resolve "$word" && [ -e "$path" ] || continue
    if root=$(checkout_of "$path") && [ -f "$root/scripts/verify.sh" ]; then judged=$path; else elsewhere=true; fi
  done
  [[ "${words[*]}" == 'dotnet format'* && "${words[*]}" != *--verify-no-changes* ]] && fix=' --fix'

  [ -z "$judged" ] && $elsewhere && return 0
  root=$(checkout_of "${judged:-$dir}") || return 0
  [ -f "$root/scripts/verify.sh" ] || return 0
  load "$root/scripts/verification.json"
  find_call "${lines[@]}" || { load "$here/verification.json"; return 0; }
  verify=$root/scripts/verify.sh
  [ "$dir" = "$root" ] && verify=scripts/verify.sh
  [ "${targets[$found]}" = none ] || accepts=' [<target>...]'
  {
    echo "Not directly: \`$shown\`. Run $verify ${names[$found]}$fix$accepts [-- <flag>...], which gives it its slot on this machine."
    echo "Everything the change needs: $verify. Targets and flags: $verify --help."
  } >&2
  exit 2
}

load "$here/verification.json"
names_a_tool "$command" || exit 0
each_command "$command" guard
exit 0
