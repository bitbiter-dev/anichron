#!/usr/bin/env bash
# Usage: scripts/merge-review.sh [--check | --resolved] [<base>]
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
set -euo pipefail

mode=''
case "${1:-}" in --check | --resolved) mode="$1"; shift ;; esac
base="${1:-origin/master}"

changed() { git diff --no-renames --name-only "$1" "$2" | sort; }

status=0
while read -r merge ours theirs extra; do
  if [ -n "$extra" ]; then
    [ "$mode" != --resolved ] || git rev-parse --short "$merge"
    continue
  fi
  [ -n "$theirs" ] || continue
  if [ "$mode" != --resolved ]; then
    fork=$(git merge-base "$ours" "$theirs")
    stray=$(
      {
        comm -23 <(changed "$ours" "$merge") <(changed "$fork" "$theirs")
        comm -23 <(changed "$theirs" "$merge") <(changed "$fork" "$ours")
      } | sort -u
    )
    if [ -n "$stray" ]; then
      echo "merge-review: merge $(git rev-parse --short "$merge") changes files outside what its sides changed:"
      sed 's/^/  /' <<<"$stray"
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
