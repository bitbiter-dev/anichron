#!/usr/bin/env bash
# Usage: scripts/land.sh
#
# Lands the current worktree's branch on master, one PR at a time on this
# machine, in the order callers arrive (the `land` lock, scripts/with-lock.sh).
# What it checks, waits for and retries is Anichron.Tools.Land.Lander; its
# LAND_* settings and their defaults are LandSettings (src/Anichron.Tools).
# Every message starts with `land: `.
#
# Exit: 0 merged and cleaned up; 1 not merged, the reason on stderr, and the PR
# a draft again if it had been marked ready and is still open, or still ready
# if its head passed every required check (run land.sh again to merge it), or
# the tool did not build; 2 usage, or refused before queueing (a LAND_*
# value that is no whole number, not on a branch, master, uncommitted work,
# or an open PR that breaks the PR shape or raises a bundle limit with no
# `Bundle limit raised:` line, Anichron.Tools.Land.PullRequestShape); 3 merged,
# but cleaning up failed.
#
# The tool is built outside the worktree it removes (scripts/tools-build.sh),
# then run once to refuse before queueing and once under the lock.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$here/.."
tool=$("$here/tools-build.sh")
dotnet "$tool" land --preflight "$@"
exec "$here/with-lock.sh" land dotnet "$tool" land "$@"
