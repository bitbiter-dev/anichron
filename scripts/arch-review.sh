#!/usr/bin/env bash
# Usage: scripts/arch-review.sh range
#        scripts/arch-review.sh file [--blocks <issue>]... '#<issue> <words>'...
#        scripts/arch-review.sh close <issue> <commit> <comment-file>
#
# The bookkeeping of an architecture review (.claude/docs/design-process.md,
# "Architecture review"), done by Anichron.Tools.ArchReview.ReviewCommand
# (src/Anichron.Tools), run by scripts/tools.sh.
#
# range: fetches master and prints the commits to review, the review's number
#   and whether its whole-codebase pass is due, by the refs/arch-review/* refs
#   on origin.
# file: puts the filed findings, given in the sequence to work them, first
#   under their release label in their milestones' orders, and links each as a
#   blocker of every --blocks issue. A high-priority issue gets no entry. A
#   finding for a later release than a --blocks issue is refused. Run again
#   after a failure, it leaves what is in place as it is.
# close: pushes the reviewed commit as refs/arch-review/<today>, then closes
#   the review issue with the file's text below a line naming the range, the
#   review's number and the ref. When only the closing fails, it prints the
#   comment to close the issue with by hand.
#
# Exit 0: done. Exit 1: refused or failed, the reason on stderr. Exit 2: usage.
# A signal's code: scripts/tools.sh.
set -euo pipefail

for arg in "$@"; do
  case "$arg" in
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
  esac
done

exec "$(dirname "${BASH_SOURCE[0]}")/tools.sh" arch-review "$@"
