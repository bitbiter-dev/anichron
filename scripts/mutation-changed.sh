#!/usr/bin/env bash
# Usage: scripts/mutation-changed.sh [--base <ref>] [--print | --matrix] [--all] [source-file ...]
#
# Runs Stryker over only the C# files changed since the merge-base with <ref>
# (default origin/master), one run per mutation target project, after the unit
# tests of those projects (not the whole suite: CI runs that). --print prints
# the Stryker arguments instead, --matrix CI's plan as JSON, and --all runs
# every target project whole, after the whole unit suite. Source files, relative
# to src/, name what changed *Tests.cs files cover when they name no source file.
# What a change selects and runs: Anichron.Tools.Mutation.MutationChanged. See
# docs/mutation-testing.md, "The scoped local run".
#
# Exit 0: planned, printed, or every run passed. Exit 1: unmapped test changes,
# failing unit tests, a failed git call, or the tool did not build. Exit 2: usage, an unknown base,
# a missing explicit file, or no target projects. A signal's code: scripts/tools.sh.
# Otherwise the worst Stryker run's status.
set -euo pipefail

for arg in "$@"; do
  case "$arg" in
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
  esac
done

exec "$(dirname "${BASH_SOURCE[0]}")/tools.sh" mutation-changed "$@"
