#!/usr/bin/env bash
# Usage: scripts/land.sh
#
# Lands the current worktree's branch on master, one PR at a time on this
# machine, in the order callers arrive (the `land` lock, scripts/with-lock.sh):
#   1. merges origin/master. A conflict aborts the merge and gives up its turn,
#      so the agent resolves it outside the lock, has it reviewed again
#      (`## Done`, below) and runs land.sh again; a merge on the branch that
#      changes a file only its other side changed, or neither did, stops it
#      (scripts/merge-review.sh);
#   2. checks the PR's `## Done` (below), then marks the branch's open PR
#      ready, waits for the runs that starts on the old head, then pushes (with
#      no open PR it stops: the draft PR comes first; with nothing to push, or
#      an old head that conflicts with master and so gets no run, it pushes
#      first and then marks the PR ready);
#   3. waits for both runs and every required check, reads `## Done` again,
#      and squash-merges. A ready PR with nothing to merge in or push, whose
#      head already passed `CI gate` and `CodeQL` and is not BEHIND, is merged
#      without a new run. When master moved while CI ran, it goes back to 1
#      keeping its turn;
#   4. removes the worktree and the local branch. GitHub deletes the remote
#      branch on merge.
# `## Done` is the dod-reviewer's block, as .claude/docs/definition-of-done.md
# shapes it: every verdict DONE, at a reviewed sha that is an ancestor of HEAD
# and followed only by merges that match git's own (merge-review.sh
# --resolved); a code fence is not read. A fix after the review is reviewed
# again on its delta, and a ruling or look applied (scripts/dod.sh).
# Refused at 2 on the first round, it stops with the PR as it was; later, as
# for a failed check.
# Every message starts with `land: `: one line per phase and per finished CI or
# CodeQL job. A `gh` call that cannot reach GitHub, or gets a 5xx or GraphQL's
# "Something went wrong", is retried until it answers, and the state read
# again then, except the merge call (below); only a conflict with master, a
# failed fetch or push, a refused `## Done`, any other `gh` failure, a failed
# run or check, the timeout, a refused or unreachable merge, or a signal stops
# it, with the reason, and gives up its turn. LAND_POLL_SECONDS is the wait
# between checks (default 30), LAND_TIMEOUT_MINUTES the longest wait for one
# round of CI and the required checks, not counting time asleep or with `gh`
# failing (default 120), LAND_MERGE_SECONDS how long a merge call that cannot
# reach GitHub, or that GitHub refuses while it reports the PR BLOCKED or
# UNKNOWN, is tried again (default 300), and LAND_MERGE_CALL_SECONDS how long
# one merge call may take (default 120). After a merge call fails or times out,
# the PR's state decides: a merged PR is cleaned up, a closed one stops it.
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
# The logic is Anichron.Tools.Land (src/Anichron.Tools). It is built outside
# the worktree it removes (scripts/tools-build.sh), then run once to refuse
# before queueing and once under the lock.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$here/.."
tool=$("$here/tools-build.sh")
dotnet "$tool" land --preflight "$@"
exec "$here/with-lock.sh" land dotnet "$tool" land "$@"
