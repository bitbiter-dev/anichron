#!/usr/bin/env bash
# Tests for dod-reviewer-bash.sh. Run: scripts/verify.sh script-tests scripts/dod-reviewer-bash.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/dod-reviewer-bash.sh"
repos=$(mktemp -d)
trap 'rm -rf "$repos"' EXIT
git_as_mira init -q "$repos/main"
git_as_mira -C "$repos/main" commit -q --allow-empty -m base
git_as_mira -C "$repos/main" worktree add -q "$repos/wt"
main=$(cd "$repos/main" && pwd -P)
export CLAUDE_PROJECT_DIR="$main"

# hook <command>: runs the hook on a Bash tool call of <command>; sets `status` and `err`.
hook() {
  err=$(jq -n --arg c "$1" '{tool_name: "Bash", tool_input: {command: $c}}' | "$script" 2>&1 >/dev/null)
  status=$?
}

allowed() {
  hook "$1"
  if [ "$status" -eq 0 ]; then pass "allows: $1"; else fail "allows: $1" 'exit 0' "exit $status: $err"; fi
}

refused() {
  local name="$1" command="$2"
  hook "$command"
  if [ "$status" -eq 2 ] && [[ "$err" == *'dod-reviewer'* ]]; then pass "refuses $name"; else fail "refuses $name" 'exit 2, naming the dod-reviewer' "exit $status: $err"; fi
}

echo 'dod-reviewer-bash.sh'

allowed 'gh pr view 856 --json headRefOid,body'
allowed 'gh pr diff 856'
allowed 'gh pr diff 856 --name-only'
allowed 'git show 0123abc:CLAUDE.md'
allowed 'git diff origin/master...HEAD -- scripts/land.sh'
allowed 'git log --oneline origin/master..HEAD'
allowed 'git rev-parse HEAD'
allowed 'git rev-parse --path-format=absolute --git-common-dir'
allowed 'git merge-base origin/master HEAD'
allowed 'gh pr view'
allowed 'gh issue view 856 --comments'
allowed 'git grep -n -F ProxyFile 0123abc -- src/Anichron.Worker'
allowed "git grep -n -e 'a b' -e Other 0123abc -- src/Anichron.API"
allowed 'git ls-tree -r --name-only 0123abc -- docs/adr'

allowed "$main/scripts/dod.sh context 123"

refused 'true, the step-0 probe' 'true'
refused 'dod.sh apply' "$main/scripts/dod.sh apply 123"
refused 'dod.sh check' "$main/scripts/dod.sh check"
refused 'dod.sh by a relative path' 'scripts/dod.sh context 123'
refused "a worktree's dod.sh" "$main/.claude/worktrees/x/scripts/dod.sh context 123"
refused 'dod.sh context with no number' "$main/scripts/dod.sh context 12a"
refused 'dod.sh context with a trailing argument' "$main/scripts/dod.sh context 12 x"
refused 'dod.sh context twice' "$main/scripts/dod.sh context 1 context 2"
hook 'scripts/dod.sh context 1'
assert_contains 'a refusal names the allowed dod.sh' "$main/scripts/dod.sh context <pr>" "$err"
CLAUDE_PROJECT_DIR='' refused 'dod.sh with no project directory' '/scripts/dod.sh context 123'
wt="$repos/wt"
CLAUDE_PROJECT_DIR="$wt" refused 'dod.sh when the project directory is a worktree' "$wt/scripts/dod.sh context 123"
CLAUDE_PROJECT_DIR="$wt" hook "$wt/scripts/dod.sh context 123"
assert_contains 'a worktree project directory is named as the reason' "only from a main checkout" "$err"
refused 'another gh command' 'gh pr merge 856'
refused 'an issue write' 'gh issue comment 856 --body x'
refused 'another git command' 'git push origin HEAD'
refused 'a prefix that is not a whole word' 'gh pr viewer 856'
refused 'a prefix in the middle of a command' 'echo gh pr view 856'
refused 'a leading space' ' gh pr view 856'
refused '--output' 'git diff --output=/tmp/x'
refused '--output as its own word' 'git log --output /tmp/x'
refused 'an empty command' ''
for char in ';' '&' '|' '<' '>' '$' '`'; do
  refused "the character $char" "gh pr view 856 ${char} true"
done
refused 'a newline' $'gh pr view 856\ntrue'
refused 'a carriage return' $'gh pr view 856\rtrue'
refused 'a command substitution' 'git show $(true)'
refused 'git grep -O' 'git grep -O pattern'
refused 'git grep -O with a program' 'git grep -Oecho pattern'
refused 'git grep -O bundled' 'git grep -nO pattern'
refused 'git grep --open-files-in-pager' 'git grep --open-files-in-pager=echo pattern'
refused 'git grep --open-files-in-pager abbreviated' 'git grep --op pattern'
refused 'git grep -O quoted' "git grep '-Oecho' pattern"
refused 'git grep -O half quoted' 'git grep -"O" pattern'
refused 'git grep -O escaped' 'git grep -\O pattern'
refused 'git grep -O built by brace expansion' 'git grep -e x -e -{N..P}perl -- a.pl'
refused 'git grep -O built by a glob' 'git grep -[N-P]sh x'
refused 'a zsh glob qualifier' "git grep x -- README.md(e:'true':)"
refused '--output built by brace expansion' 'git diff --outp{u,}t=/tmp/x'
for char in '{' '}' '*' '?' '[' ']' '(' ')' '!' '^' '#'; do
  refused "the character $char" "git grep x${char} 0123abc"
done

err=$(printf '{"tool_name":"Bash","tool_input":{}}' | "$script" 2>&1 >/dev/null); status=$?
if [ "$status" -eq 2 ]; then pass 'refuses a call with no command'; else fail 'refuses a call with no command' 'exit 2' "exit $status: $err"; fi

err=$(printf 'not json' | "$script" 2>&1 >/dev/null); status=$?
if [ "$status" -eq 2 ]; then pass 'refuses input it cannot read'; else fail 'refuses input it cannot read' 'exit 2' "exit $status: $err"; fi

mkdir "$repos/tools"
printf '#!/bin/sh\nexit 1\n' >"$repos/tools/awk"
chmod +x "$repos/tools/awk"
PATH="$repos/tools:$PATH" refused 'a command it cannot split' 'git grep -n x'

finish_tests
