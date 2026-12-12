#!/usr/bin/env bash
# Claude Code PreToolUse hook (Bash) of the dod-reviewer subagent, wired in
# .claude/agents/dod-reviewer.md.
#
# Allows one read command at a time: a command that starts with `gh pr view`,
# `gh pr diff`, `gh issue view`, `git show`, `git diff`, `git log`, `git rev-parse`,
# `git merge-base`, `git grep` or `git ls-tree`, as a whole word, and is written only
# in letters, digits, spaces and _ . / : = , @ ~ + % ' " -. That leaves out every
# shell metacharacter, newline, glob, brace and zsh glob qualifier.
# Refuses `--output`. In `git grep` it also refuses `-O` alone or bundled (`-nO`) and
# `--open-files-in-pager` or an abbreviation (`--op`), quoted or not.
#
# Exit 0: allowed. Exit 2: refused, the reason on stderr.
set -uo pipefail

refuse() { printf 'dod-reviewer: %s\n' "$1" >&2; exit 2; }

command=$(jq -er '.tool_input.command | strings' 2>/dev/null) || refuse 'cannot read the command'

[[ "$command" =~ ^[A-Za-z0-9\ _./:=,@~+%\'\"-]+$ ]] || refuse "only letters, digits, spaces and _ . / : = , @ ~ + % ' \" -: $command"
case "$command" in *--output*) refuse '--output writes a file' ;; esac

case "$command" in
  'git grep '*)
    unquoted=${command//[\'\"]/}
    read -ra words <<<"$unquoted"
    for word in "${words[@]}"; do
      case "$word" in
        --op* | -O* | -[!-]*O*) refuse 'git grep -O and --open-files-in-pager run a program' ;;
      esac
    done
    ;;
esac

for prefix in 'gh pr view' 'gh pr diff' 'gh issue view' 'git show' 'git diff' 'git log' 'git rev-parse' 'git merge-base' 'git grep' 'git ls-tree'; do
  case "$command" in "$prefix" | "$prefix "*) exit 0 ;; esac
done
refuse "not a command the header allows: $command"
