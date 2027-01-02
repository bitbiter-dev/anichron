#!/usr/bin/env bash
# Usage: scripts/mutation-changed.sh [--base <ref>] [--print | --matrix] [--all] [source-file ...]
#        scripts/mutation-changed.sh --retest [--base <ref>]
#        scripts/mutation-changed.sh --weekly [--base <ref>]
#
# Runs Stryker over only the C# files changed since the merge-base with <ref>
# (default origin/master), one run per mutation target project, after the unit
# tests of those projects (not the whole suite: CI runs that). --print prints
# the Stryker arguments instead, --matrix CI's plan as JSON, and --all runs
# every target project whole, after the whole unit suite. Source files, relative
# to src/, name what changed *Tests.cs files cover when they name no source file.
# A changed test support file sweeps only the sources whose kills it can weaken,
# or its project whole when no earlier recorded run can tell; --matrix always
# whole. The run says which. What a change selects and runs:
# Anichron.Tools.Mutation.MutationChanged. See docs/mutation-testing.md, "The
# scoped local run".
#
# A weekly-only project (scripts/mutation-targets.sh) is mutated only by --all,
# by --weekly, which runs those projects alone, whole, after their unit tests,
# and through a source file named here. Its other changes are named and left out.
#
# --retest retests only the files in which the branch's last recorded run left a
# mutant undetected, the source files changed since and those a changed test
# support file narrows to, and ends with what it left out
# (Anichron.Tools.Mutation.MutationRetest). See "The retest" there.
#
# Exit 0: planned, printed, or every run passed. Exit 1: unmapped test changes,
# failing unit tests, a retest without a usable earlier run or after a change it
# cannot cover, a failed git call, an unreadable runner setting, or the tool did
# not build. Exit 2: usage, an unknown base, a missing explicit file, or no
# target projects (--weekly: no weekly-only one). A signal's code:
# scripts/tools.sh. Otherwise the worst Stryker run's status, or a handed-over
# run's.
#
# A clone's git config anichron.mutationRunner can hand the run over
# (scripts/mutation-hand-over.sh).
set -euo pipefail

for arg in "$@"; do
  case "$arg" in
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
  esac
done

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/mutation-hand-over.sh"
hand_over anichron.mutationRunner "$@"
exec "$here/tools.sh" mutation-changed "$@"
