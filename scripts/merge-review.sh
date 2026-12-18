#!/usr/bin/env bash
# Usage: scripts/merge-review.sh [--check | --resolved] [<base>]
#        scripts/merge-review.sh --staged
#
# Reviews every merge in <base>..HEAD (default origin/master); only
# --resolved reads one of more than two parents.
#
# A merge may differ from git's own merge of its sides (renames followed) only
# in a file git could not merge or both sides changed. Any other file it leaves
# different is named and the exit status is 1: a conflict resolution lost or
# added work there.
#
# Without --check, each merge whose result differs from git's own merge (a
# conflict resolved by hand) is printed as its remerge-diff, for review against
# both sides. A clean merge prints nothing.
#
# --resolved prints only the short sha of each merge that differs from git's
# own, or has more than two parents, one per line, and exits 0
# (scripts/land.sh).
#
# A failing git command that lists or compares the merges fails the run.
#
# --staged applies the same rule to the index while a merge of one head is
# concluded (the pre-commit hook), so a merge commit holds only the merge and
# its conflict resolution. Any other commit passes.
set -euo pipefail

mode=''
case "${1:-}" in --check | --resolved | --staged) mode="$1"; shift ;; esac
base="${1:-origin/master}"

changed() { git diff --no-renames --name-only "$1" "$2" | sort; }

# stray <result> <ours> <theirs>: the files <result> leaves different from
# git's own merge, apart from those git could not merge and those both sides
# changed.
stray() {
  local fork auto ours theirs result free
  fork=$(git merge-base "$2" "$3") || return 2
  auto=$(git merge-tree --write-tree --name-only --no-messages "$2" "$3") || [ $? -eq 1 ] || return 2
  auto=$(sed '/^$/,$d' <<<"$auto")
  ours=$(changed "$fork" "$2") || return 2
  theirs=$(changed "$fork" "$3") || return 2
  result=$(changed "$(head -n 1 <<<"$auto")" "$1") || return 2
  free=$(
    {
      tail -n +2 <<<"$auto"
      comm -12 <(printf '%s\n' "$ours") <(printf '%s\n' "$theirs")
    } | grep -v '^$' | sort -u
  )
  comm -23 <(printf '%s\n' "$result") <(printf '%s\n' "$free")
}

if [ "$mode" = --staged ]; then
  heads=$(git rev-parse --git-path MERGE_HEAD)
  [ -f "$heads" ] && [ "$(wc -l <"$heads")" -eq 1 ] || exit 0
  tree=$(git write-tree) || exit 1
  files=$(stray "$tree" HEAD "$(cat "$heads")")
  [ -n "$files" ] || exit 0
  echo "merge-review: this merge changes files outside what its sides changed:"
  sed 's/^/  /' <<<"$files"
  echo "Commit the merge with only its conflict resolution, then commit the fix after it."
  exit 1
fi

merges=$(git rev-list --merges --parents "$base..HEAD")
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
done <<<"$merges"

exit "$status"
