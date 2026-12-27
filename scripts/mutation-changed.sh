#!/usr/bin/env bash
# Usage: scripts/mutation-changed.sh [--base <ref>] [--print | --matrix] [--all] [source-file ...]
#        scripts/mutation-changed.sh --retest [--base <ref>]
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
# --retest retests only the files in which the branch's last recorded run left a
# mutant undetected, the source files changed since and those a changed test
# support file narrows to, and ends with what it left out
# (Anichron.Tools.Mutation.MutationRetest). See "The retest" there.
#
# Exit 0: planned, printed, or every run passed. Exit 1: unmapped test changes,
# failing unit tests, a retest without a usable earlier run or after a change it
# cannot cover, a failed git call, or the tool did not build. Exit 2: usage, an unknown base,
# a missing explicit file, or no target projects. A signal's code: scripts/tools.sh.
# Otherwise the worst Stryker run's status. A handed-over run exits with its
# runner's status, 126 or 127 when that cannot start.
#
# A clone whose git config names an executable (absolute path) in
# anichron.mutationRunner hands its runs to it, arguments unchanged, --print and
# --matrix excepted. A runner that has the run done here calls this script with
# ANICHRON_MUTATION_HERE=1.
set -euo pipefail

runner=''
if [ -z "${ANICHRON_MUTATION_HERE:-}" ]; then
  unset_status=1
  runner=$(git config --type=path --get anichron.mutationRunner) || [ $? -eq "$unset_status" ] || {
    echo 'mutation-changed: cannot read anichron.mutationRunner from the git config' >&2
    exit 1
  }
fi

for arg in "$@"; do
  case "$arg" in
    --print|--matrix) runner='' ;;
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
  esac
done

if [ -n "$runner" ]; then
  exec "$runner" "$@"
fi
exec "$(dirname "${BASH_SOURCE[0]}")/tools.sh" mutation-changed "$@"
