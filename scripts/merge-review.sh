#!/usr/bin/env bash
# Usage: scripts/merge-review.sh [--check | --resolved] [<base>]
#        scripts/merge-review.sh --staged
#
# Reviews every merge in <base>..HEAD (default origin/master); only
# --resolved reads one of more than two parents.
#
# A merge may change a file one side changed only to that side's version. A
# file the merge leaves different from the side that alone changed it, or
# changes when neither side did, is named and the exit status is 1: a conflict
# resolution lost or added work there.
#
# Without --check, each merge whose result differs from git's own merge (a
# conflict resolved by hand) is printed as its remerge-diff, for review against
# both sides. A clean merge prints nothing.
#
# --resolved prints only the short sha of each merge that differs from git's
# own, or has more than two parents, one per line, and exits 0
# (scripts/land.sh).
#
# --staged applies the same rule to the index while a merge is concluded
# (the pre-commit hook), so a merge commit holds only the merge and its
# conflict resolution. Without a merge in progress it passes.
set -euo pipefail

mode=''
case "${1:-}" in --check | --resolved | --staged) mode="$1"; shift ;; esac
base="${1:-origin/master}"

changed() { git diff --no-renames --name-only "$1" "$2" | sort; }

# stray <result> <ours> <theirs>: the files <result> changes outside what its sides changed.
stray() {
  local fork
  fork=$(git merge-base "$2" "$3")
  {
    comm -23 <(changed "$2" "$1") <(changed "$fork" "$3")
    comm -23 <(changed "$3" "$1") <(changed "$fork" "$2")
  } | sort -u
}

if [ "$mode" = --staged ]; then
  theirs=$(git rev-parse -q --verify MERGE_HEAD) || exit 0
  files=$(stray "$(git write-tree)" HEAD "$theirs")
  [ -n "$files" ] || exit 0
  echo "merge-review: this merge changes files outside what its sides changed:"
  sed 's/^/  /' <<<"$files"
  echo "Commit the merge with only its conflict resolution, then commit the fix after it."
  exit 1
fi

status=0
while read -r merge ours theirs extra; do
  if [ -n "$extra" ]; then
    [ "$mode" != --resolved ] || git rev-parse --short "$merge"
    continue
  fi
  [ -n "$theirs" ] || continue
  if [ "$mode" != --resolved ]; then
    files=$(stray "$merge" "$ours" "$theirs")
    if [ -n "$files" ]; then
      echo "merge-review: merge $(git rev-parse --short "$merge") changes files outside what its sides changed:"
      sed 's/^/  /' <<<"$files"
      status=1
    fi
  fi
  [ "$mode" != --check ] || continue
  resolution=$(git show --remerge-diff --format= "$merge")
  [ -n "$resolution" ] || continue
  if [ "$mode" = --resolved ]; then
    git rev-parse --short "$merge"
  else
    echo "merge-review: merge $(git rev-parse --short "$merge") was resolved by hand; check each hunk against both sides:"
    echo "$resolution"
  fi
done < <(git rev-list --merges --parents "$base..HEAD")

exit "$status"
