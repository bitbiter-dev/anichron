#!/usr/bin/env bash
# Usage: branch-name-guard.sh <old sha> <new sha> <flag>, git's post-checkout arguments
#
# Called last by .husky/post-checkout. Fails when the branch just checked out names
# neither its issue nor that it has none, so /next-work can show the issue as in
# progress before there is a PR (Anichron.Tools.IssueNumbers.OfBranch reads the
# numbers). git has created the branch by then: the message says how to rename it.
#
# Passes:
# - <type>/<issue>-<slug>, with one issue number or more. A slug of digits alone fails:
#   OfBranch would not read a last number. So does a date before the slug, which it
#   leaves out or reads as issues. Start no slug with a number of its own: it passes,
#   but fix/1543-200-percent-zoom names the issues 1543 and 200;
# - <type>/no-issue-<slug>;
# - master, Renovate's branches, and the worktree-agent- branches Claude Code makes for
#   its subagents;
# - a detached HEAD, and a checkout of files (flag 0).
#
# Exit 0: passes. Exit 1: the rule and the rename on stderr.
set -euo pipefail

[ "${3:-}" = 1 ] || exit 0
branch=$(git symbolic-ref --quiet --short HEAD) || exit 0

case "$branch" in
  master | renovate/* | worktree-agent-*) exit 0 ;;
esac

dated='^[a-z]+/([0-9]+-)*[0-9]{4}-[0-9]{2}-[0-9]{2}-'
named='^[a-z]+/(([0-9]+-)+[0-9]*[^0-9-]|no-issue-.)'
if [[ "$branch" =~ $named && ! "$branch" =~ $dated ]]; then exit 0; fi

{
  printf "The branch '%s' is checked out, but its name must be <type>/<issue>-<slug>, or <type>/no-issue-<slug> for work without an issue.\n" "$branch"
  printf 'Start the slug with no number: it would count as another issue.\n'
  printf 'Rename it before you start: git branch -m %q <type>/<issue>-<slug>\n' "$branch"
} >&2
exit 1
