#!/usr/bin/env bash
# Usage: scripts/slots.sh [--watch | --skips-queue | --since]
#
# Shows the machine's `heavy`, `light` and `land` locks: how many slots each
# has, which runs hold them (●), which keep one from later work between two of
# their steps (◌), and which wait (○), in the order they are served, with each
# run's worktree and how long it has held or waited; a kept slot says no time. A
# run with the label skips-queue says so; a landing under way says its step, and
# its PR once known. A run from an older worktree says less.
# With `git config anichron.remoteSlots <number>`, the runs of the clone's own
# mutation runner (scripts/mutation-hand-over.sh) are a lock of their own, `remote`.
# The runner keeps them in the queue anichron-locks/remote.queue, in the format of
# Anichron.Tools.Processes.LockDirectory: a ticket, a .command and a .turn file
# each, changed only while it holds the lock on remote.lock. It serves those that
# --skips-queue says go first before the others, and among each those whose work
# started earlier, as --since says, which it writes as Since in the .turn file.
# With `git config anichron.remoteStatus <absolute path>` too, the board runs that
# program with the argument `status`, and says each line it prints beside the
# counts of `remote`, such as whether its machine answers: once, or every half
# minute with --watch. A failure, or 15 seconds without an answer, reads
# "status unknown".
# --watch shows it again every few seconds, until Ctrl-C. It takes no slot and
# asks GitHub nothing: Anichron.Tools.Slots (src/Anichron.Tools), run by
# scripts/tools.sh.
# --skips-queue shows no board: it asks GitHub whether the checked-out branch's
# work has the label skips-queue, and exits 0 when it has, otherwise 1.
# --since shows none either: it prints when that work first asked for a slot, in
# UTC to the second, and makes it now when it had not; nothing on master or a
# detached HEAD, where a run counts from its arrival.
#
# Exit 0: shown or printed. Exit 1: git or the tool's build failed, or a slot
# setting is no number. Exit 2: usage.
# A signal's code: scripts/tools.sh.
set -euo pipefail

for arg in "$@"; do
  case "$arg" in
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
  esac
done

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$here/.."
exec "$here/tools.sh" slots "$@"
