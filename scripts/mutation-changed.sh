#!/usr/bin/env bash
# Usage: scripts/mutation-changed.sh [--base <ref>] [--print | --matrix] [--all] [source-file ...]
#
# Runs Stryker over only the C# files changed since the merge-base with <ref>
# (default origin/master): committed, staged, unstaged and untracked. A changed
# test file <Name><Suffix>Tests.cs in <Project>.Tests.Unit selects, in <Project>,
# the file <Name><Suffix>.cs, else the file declaring that type, else the file
# named after the longest leading CamelCase part of it (ProxySweepEndpointsHttp
# finds ProxySweepEndpoints.cs).
# The tests of a project that is no mutation target (Anichron.Testing) are not
# mutated. Test changes that map to no source file exit 1 unless the source
# files they cover are passed explicitly, as paths relative to src/.
#
# Before Stryker, the unit suite runs once: a failing test fails its project's
# run. A failing suite exits 1 with no Stryker run.
#
# One Stryker run per mutation target project (scripts/mutation-targets.sh),
# through scripts/stryker-sweep.sh, so against that project's own unit test
# project, one after another, each with its own TMPDIR. Every run goes ahead;
# the exit status is the worst of them. Files outside every target project are
# named and skipped. --all runs every target project, whole: the local full
# sweep.
#
# --matrix prints CI's plan instead, as JSON: {"scope", "projects": [{"name",
# "project", "args", "reason"}]}, one entry per Stryker run, its args for
# scripts/stryker-sweep.sh, and "reason" only on a project run whole. A changed
# *Tests.cs that names no single source file adds a run "<Project> (changed
# tests)" with --since:<merge-base>, which tests the mutants its tests cover,
# minus that project's changed sources. A change a scoped run cannot see runs
# whole, in a local run as in the plan:
#   - its own project: a non-C# or deleted C# file in a target project or its
#     unit test project (a lock file, a project file);
#   - every target project: a root build input (Directory.*, .editorconfig,
#     stryker-config.json, the solution), a central package change beyond its
#     versions, a non-C# file in a project that is no mutation target, or a
#     changed dotnet-stryker version in .config/dotnet-tools.json; in the plan
#     also a changed test file not named *Tests.cs that names no source file,
#     and a C# file in a project that is no mutation target (Anichron.Testing,
#     a test double, a test base class), which a local run asks the sources
#     for, or names;
#   - nothing: a version-only central package change (its changed lock files
#     count), the lock file of a project that is no target, a file in no .NET
#     project, or in the tests of a project that is no target.
# The scope is "full" when every target project runs whole, as with --all,
# else "changed", possibly with no projects. The paths in stryker-config.json's
# since.ignore-changes-in, the LFS fixtures among them, are left out of every
# list.
#
# Unit tests and Stryker run under the heavy lock (scripts/with-lock.sh).
# A local pre-check only; the full sweep in CI is the authority. See
# docs/mutation-testing.md, "The scoped local run".
#
# Exit 0: planned, printed, or every run passed. Exit 1: unmapped test changes,
# failing unit tests, a signal, or the tool did not build. Exit 2: usage, an unknown
# base, a missing explicit file, or no target projects. Otherwise the worst
# Stryker run's status.
#
# The logic is Anichron.Tools.Mutation (src/Anichron.Tools), built by
# scripts/tools-build.sh.
set -euo pipefail

for arg in "$@"; do
  case "$arg" in
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
  esac
done

tool=$("$(dirname "${BASH_SOURCE[0]}")/tools-build.sh")
exec dotnet "$tool" mutation-changed "$@"
