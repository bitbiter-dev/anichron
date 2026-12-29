#!/usr/bin/env bash
# Tests for lfs-pointers.sh against throwaway local repositories.
# Run: scripts/verify.sh script-tests scripts/lfs-pointers.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/lfs-pointers.sh"

work=$(mktemp -d "${TMPDIR:-/tmp}/lfs-pointers-test.XXXXXXXX") \
  || { echo 'could not create a temp dir' >&2; exit 1; }
[ -n "$work" ] && [ -d "$work" ] || { echo 'temp dir is not usable' >&2; exit 1; }
trap 'rm -rf "$work"' EXIT

repo=0
new_repo() {
  repo=$((repo + 1))
  git init --quiet "$work/$repo" || { echo 'could not create a throwaway repo' >&2; exit 1; }
  cd "$work/$repo" || { echo 'could not enter the throwaway repo' >&2; exit 1; }
  git config filter.lfs.clean 'git-lfs clean -- %f'
  git config filter.lfs.smudge 'git-lfs smudge -- %f'
  git config filter.lfs.process 'git-lfs filter-process'
  git config filter.lfs.required true
  printf '*.jpg filter=lfs diff=lfs merge=lfs -text\n' > .gitattributes
  printf 'hello\n' > readme.md
  git add .gitattributes readme.md
}

binary() { printf 'JFIF\0\1\2\3' > "$1"; }
guard_passes() { assert_exit "$1" 0 '' "$script"; }
guard_fails() { assert_exit "$1" 1 "$2" "$script"; }

echo "text and pointers"

new_repo
guard_passes 'only text files'

new_repo
binary photo.jpg
git add photo.jpg
guard_passes 'a binary stored through LFS'

new_repo
: > empty.dat
git add empty.dat
guard_passes 'an empty file'

echo "binaries outside LFS"

new_repo
binary blob.bin
git add blob.bin
guard_fails 'a staged binary outside .gitattributes' 'blob.bin'

new_repo
binary blob.bin
git add blob.bin
git -c user.name=t -c user.email=t@example.com commit --quiet -m binary
guard_fails 'a committed binary outside .gitattributes' 'blob.bin'

new_repo
binary photo.jpg
git -c filter.lfs.process= -c filter.lfs.clean=cat -c filter.lfs.required=false add photo.jpg
guard_fails 'a binary matching .gitattributes but staged without LFS' 'photo.jpg'

new_repo
binary 'my photo.bin'
git add 'my photo.bin'
guard_fails 'a path with a space is named whole' '  my photo.bin'

new_repo
binary one.bin
binary two.bin
git add one.bin two.bin
out=$("$script" 2>&1)
assert_contains 'every binary is named, not only the first (one)' 'one.bin' "$out"
assert_contains 'every binary is named, not only the first (two)' 'two.bin' "$out"

echo "the working tree"

new_repo
binary blob.bin
guard_passes 'an untracked binary, which the index does not hold'
assert_exit 'an untracked binary in the working tree' 1 'blob.bin' "$script" --working-tree
assert_eq 'the index stays as it was' '' "$(git ls-files blob.bin)"
printf 'blob.bin\n' > .gitignore
assert_passes 'an ignored binary' "$script" --working-tree

new_repo
binary photo.jpg
assert_passes 'an untracked binary that LFS would store' "$script" --working-tree

new_repo
binary readme.md
assert_exit 'a text file changed to binary' 1 'readme.md' "$script" --working-tree

new_repo
assert_exit 'an unknown option' 2 'usage' "$script" --worktree

new_repo
binary blob.bin
git add blob.bin
mkdir sub
cd sub || { echo 'could not enter the subdirectory' >&2; exit 1; }
guard_fails 'runs from a subdirectory' 'blob.bin'

finish_tests
