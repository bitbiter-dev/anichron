#!/usr/bin/env bash
# Usage: scripts/land.sh
#
# Lands the current worktree's branch on master, one PR at a time on this
# machine, the work that started first before the others, work labelled
# skips-queue before all (the `land` lock, Anichron.Tools.Processes.LockQueue).
# What it checks, waits for and retries is Anichron.Tools.Land.Lander; its
# LAND_* settings and their defaults are LandSettings (src/Anichron.Tools).
# The tool's own lines start with `land: `; what git and gh print is shown as
# they print it.
#
# Exit: 0 merged and cleaned up; 1 not merged, the reason on stderr, or the tool
# did not build. A PR stopped before its ## Done was accepted stays as it was.
# After that, one still open is made a draft and its unfinished CI and CodeQL
# runs are cancelled; the last line says if it could not be made one. It stays
# ready if its head passed every required check and its CI and CodeQL runs, and
# no new run is awaited: run land.sh again to merge it.
# 4 not merged and made a draft like that, but because a CI or CodeQL job
# failed: the unfinished runs go on, and it prints the command that waits for
# each, looking a minute for one not listed yet. With none unfinished it is 1.
# 2 usage, or refused before queueing
# (Anichron.Tools.Land.LandSettings and Preflight); 3 merged, but cleaning up
# failed or stopped by a signal; before the merge, a signal's code
# (scripts/tools.sh).
#
# The tool's build lies outside the worktree it removes and is kept while this
# process runs (scripts/tools-build.sh). It runs once to refuse before queueing
# and once, under this pid, to take its turn and land.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$here/.."
tool=$("$here/tools-build.sh" $$)
dotnet "$tool" land --preflight "$@"
exec dotnet "$tool" land "$@"
