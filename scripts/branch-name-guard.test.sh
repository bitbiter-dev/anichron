#!/usr/bin/env bash
# Tests for branch-name-guard.sh through the real .husky/post-checkout, in a
# throwaway repository. git-lfs and Husky's generated _/husky.sh are stand-ins.
# Run: scripts/verify.sh script-tests scripts/branch-name-guard.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"

work=$(mktemp -d "${TMPDIR:-/tmp}/branch-name-guard-test.XXXXXXXX") \
  || { echo 'could not create a temp dir' >&2; exit 1; }
[ -n "$work" ] && [ -d "$work" ] || { echo 'temp dir is not usable' >&2; exit 1; }
trap 'rm -rf "$work"' EXIT

mkdir -p "$work/bin" "$work/main/.husky/_" "$work/main/scripts"
export LFS_LOG="$work/lfs.log"
printf '#!/bin/sh\necho "$*" >> "$LFS_LOG"\n' > "$work/bin/git-lfs"
chmod +x "$work/bin/git-lfs"
export PATH="$work/bin:$PATH"

cat > "$work/main/.husky/_/husky.sh" <<'HUSKY'
if [ -z "$husky_skip_init" ]; then
  export husky_skip_init=1
  sh -e "$0" "$@"
  exit $?
fi
HUSKY
cp "$here/../.husky/post-checkout" "$work/main/.husky/"
cp "$here/branch-name-guard.sh" "$work/main/scripts/"

cd "$work/main" || exit 1
git_as_mira init --quiet || { echo 'could not create a throwaway repo' >&2; exit 1; }
echo hello > readme.md
git add readme.md
git_as_mira commit --quiet -m 'first' || { echo 'could not commit' >&2; exit 1; }
git config core.hooksPath "$work/main/.husky"

rule='<type>/<issue>-<slug>'

creates() { assert_passes "$1" git checkout -b "$1"; }
refuses() { assert_fails "$1" "$rule" git checkout -b "$1"; }

echo 'names that pass'
creates feat/1545-branch-name-guard
creates fix/1525-1529-slug
creates feat/1545-2fa
creates perf/no-issue-mutation-prep
creates fix/no-issue-404-page
creates renovate/major-dotnet
creates worktree-agent-a2df3a71146945482
assert_passes 'master' git checkout master

echo 'names that fail'
refuses feat/opening-setting-goes
refuses fix/hidden-heading-1425
refuses arch-rules-1405
refuses 1545-no-type
refuses fix/1545
refuses fix/1545-
refuses fix/1525-1529
refuses Fix/1545-slug
refuses fix-ui/1545-slug
refuses fix/no-issue
refuses fix/no-issue-
refuses fix/2026-12-29-dated
refuses fix/2026-12-29-1545-dated
refuses fix/1545-2026-12-29-dated
refuses worktree-1545-slug
refuses mastery

assert_fails 'the message says a number in the slug counts as an issue' 'Start the slug with no number' git checkout -b fix/slug

echo 'each command that creates a branch'
assert_passes 'git switch -c, a good name' git switch -c fix/1-switched
assert_fails 'git switch -c, a bad name' 'git branch -m fix/switched' git switch -c fix/switched
assert_eq 'the branch is there to rename' fix/switched "$(git branch --show-current)"
assert_passes 'git worktree add -b, a good name' git worktree add -b fix/2-tree "$work/good"
assert_fails 'git worktree add -b, a bad name' 'git branch -m fix/tree' git worktree add -b fix/tree "$work/bad"
assert_file 'the worktree is complete' "$work/bad/readme.md"
assert_passes 'the rename works from another worktree' git branch -m fix/tree fix/3-tree
assert_eq 'the worktree is on the new name' fix/3-tree "$(git -C "$work/bad" branch --show-current)"

echo 'checkouts of no branch'
assert_passes 'a file, on a badly named branch' git checkout -- readme.md
assert_passes 'a detached checkout' git checkout --detach
assert_passes 'a detached worktree' git worktree add --detach "$work/detached"

echo 'Git LFS'
: > "$LFS_LOG"
git switch --quiet -c fix/after-lfs 2>/dev/null
assert_contains 'its part ran before the failure' 'post-checkout ' "$(cat "$LFS_LOG")"

finish_tests
