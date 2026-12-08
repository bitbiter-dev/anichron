#!/usr/bin/env bash
# Usage: scripts/merge-review.sh [--check] [<base>]
#
# Reviews every two-parent merge in <base>..HEAD (default origin/master).
#
# A merge may change a file one side changed only to that side's version. A
# file the merge leaves different from the side that alone changed it, or
# changes when neither side did, is named and the exit status is 1: a conflict
# resolution lost or added work there.
#
# Without --check, each merge whose result differs from git's own merge (a
# conflict resolved by hand) is printed as its remerge-diff, for review against
# both sides. A clean merge prints nothing.
set -euo pipefail

check_only=''
if [ "${1:-}" = --check ]; then check_only=1; shift; fi
base="${1:-origin/master}"

changed() { git diff --no-renames --name-only "$1" "$2" | sort; }

status=0
while read -r merge ours theirs extra; do
  [ -n "$theirs" ] && [ -z "$extra" ] || continue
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
  if [ -z "$check_only" ]; then
    resolution=$(git show --remerge-diff --format= "$merge")
    if [ -n "$resolution" ]; then
      echo "merge-review: merge $(git rev-parse --short "$merge") was resolved by hand; check each hunk against both sides:"
      echo "$resolution"
    fi
  fi
done < <(git rev-list --merges --parents "$base..HEAD")

exit "$status"
