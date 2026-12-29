#!/usr/bin/env bash
# Claude Code PreToolUse hook (Bash) of the dod-reviewer subagent, wired in
# .claude/agents/dod-reviewer.md.
#
# Allows `$CLAUDE_PROJECT_DIR/scripts/dod.sh context <pr>` (that absolute path,
# compared here, and only while $CLAUDE_PROJECT_DIR is a main checkout, not a
# worktree), and one read command at a time: a command that starts with
# `gh pr view`,
# `gh pr diff`, `gh issue view`, `git show`, `git diff`, `git log`, `git rev-parse`,
# `git merge-base`, `git grep` or `git ls-tree`, as a whole word, and is written only
# in letters, digits, spaces and _ . / : = , @ ~ + % ' " -. That leaves out every
# shell metacharacter, newline, glob, brace and zsh glob qualifier.
# Refuses `--output`. In `git grep` it also refuses `-O` alone or bundled (`-nO`) and
# `--open-files-in-pager` or an abbreviation (`--op`), quoted or not, in the words
# scripts/command-words.sh splits.
#
# Exit 0: allowed. Exit 2: refused, the reason on stderr.
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
# shellcheck source=command-words.sh
source "$here/command-words.sh" || exit 2

refuse() { printf 'dod-reviewer: %s\n' "$1" >&2; exit 2; }

command=$(jq -er '.tool_input.command | strings' 2>/dev/null) || refuse 'cannot read the command'

[[ "$command" =~ ^[A-Za-z0-9\ _./:=,@~+%\'\"-]+$ ]] || refuse "only letters, digits, spaces and _ . / : = , @ ~ + % ' \" -: $command"
case "$command" in *--output*) refuse '--output writes a file' ;; esac

no_open_files() {
  [ "$1 ${2-}" = 'git grep' ] || return 0
  local word
  for word in "${@:3}"; do
    case "$word" in
      --op* | -O* | -[!-]*O*) refuse 'git grep -O and --open-files-in-pager run a program' ;;
    esac
  done
}
each_command "$command" no_open_files || refuse 'cannot split the command into words'

main_checkout() {
  local git_dir common
  git_dir=$(git -C "$1" rev-parse --absolute-git-dir 2>/dev/null) || return 1
  common=$(git -C "$1" rev-parse --path-format=absolute --git-common-dir 2>/dev/null) || return 1
  [ "$git_dir" = "$common" ]
}

dod="${CLAUDE_PROJECT_DIR:-}/scripts/dod.sh"
if [ -n "${CLAUDE_PROJECT_DIR:-}" ] && main_checkout "$CLAUDE_PROJECT_DIR" && [[ "$command" =~ ^([^\ ]+)\ context\ [0-9]+$ ]] && [ "${BASH_REMATCH[1]}" = "$dod" ]; then
  exit 0
fi

for prefix in 'gh pr view' 'gh pr diff' 'gh issue view' 'git show' 'git diff' 'git log' 'git rev-parse' 'git merge-base' 'git grep' 'git ls-tree'; do
  case "$command" in "$prefix" | "$prefix "*) exit 0 ;; esac
done
main_checkout "${CLAUDE_PROJECT_DIR:-.}" || refuse "not a command the header allows (dod.sh only from a main checkout's project directory, or a read command): $command"
refuse "not a command the header allows ($dod context <pr>, or a read command): $command"
