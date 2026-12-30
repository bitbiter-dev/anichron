#!/usr/bin/env bash
# Usage: scripts/with-lock.sh <name> <command> [args...]
#
# Runs <command> holding the machine-wide lock <name>, shared by every worktree
# of this repository and handed out in the order callers arrive, to one at a
# time. Each caller takes the next ticket in a queue under the common git dir: a
# symlink naming its PID and start time (in the C locale and UTC), beside a <pid>.command file naming its
# command. It waits while a live ticket is ahead of it, saying its place and the
# first holder whenever they change and when the wait ends, and removes the
# tickets of processes that have gone. Its own ticket goes when it exits, so a
# caller that runs again joins the back. TERM, HUP and INT go to the command,
# and the lock is released only once it has exited.
# The locks `light`, `heavy` and `land` are the tools'
# (Anichron.Tools.Processes.LockQueue), in queues of the same format.
# WITH_LOCK_POLL_SECONDS is the wait between checks (default 10).
#
# Exit: the command's status; 2 on a usage error.
set -euo pipefail

# shellcheck source=processes.sh
source "$(dirname "${BASH_SOURCE[0]}")/processes.sh"

# The queue's tickets, oldest first.
tickets() { ls "$queue" | { grep -E '^[0-9]+$' || true; } | sort -n; }

# Takes the ticket after the newest one; sets `ticket`, which is another's when
# a signal comes as the two race for it.
take_ticket() {
  local newest next
  while :; do
    newest=$(tickets | tail -n 1)
    next=$(printf '%010d' $((10#${newest:-0} + 1)))
    ticket=$next
    ! ln -s "$me" "$queue/$next" 2>/dev/null || return 0
  done
}

# Sets `ahead` to the live tickets before ours, removing those of processes
# that have gone.
read_ahead() {
  local t holder
  ahead=()
  for t in $(tickets); do
    [ "$t" != "$ticket" ] || return 0
    holder=$(readlink "$queue/$t" 2>/dev/null) || continue
    if alive "$holder"; then
      ahead+=("$t")
    elif rm "$queue/$t" 2>/dev/null; then
      rm -f "$queue/${holder%%@*}.command"
      echo "with-lock: skipped process ${holder%%@*} in the $name queue, which has exited" >&2
    fi
  done
}

main() {
  if [ "$#" -lt 2 ]; then
    echo 'usage: with-lock.sh <name> <command> [args...]' >&2
    exit 2
  fi
  name="$1"
  shift
  case "$name" in
    '' | *[!A-Za-z0-9_-]*) echo "with-lock: invalid lock name: '$name'" >&2; exit 2 ;;
  esac

  local poll="${WITH_LOCK_POLL_SECONDS:-10}" announced='' place holder
  queue="$(git rev-parse --path-format=absolute --git-common-dir)/anichron-locks/$name.queue"
  mkdir -p "$queue"
  me=$(identity $$)
  ticket=''

  trap 'rm -f "$queue/$$.command"; [ "$(readlink "$queue/$ticket")" != "$me" ] || rm -f "$queue/$ticket"' EXIT
  trap 'exit 143' TERM HUP INT
  printf '%s\n' "$*" >"$queue/$$.command"
  take_ticket

  while read_ahead; [ "${#ahead[@]}" -gt 0 ]; do
    holder=$(readlink "$queue/${ahead[0]}" 2>/dev/null) || continue
    place="behind ${#ahead[@]}, held by process ${holder%%@*}: $(cat "$queue/${holder%%@*}.command" 2>/dev/null || true)"
    if [ "$announced" != "$place" ]; then
      echo "with-lock: waiting for the $name lock, $place" >&2
      announced="$place"
    fi
    sleep "$poll"
  done
  [ -z "$announced" ] || echo "with-lock: took the $name lock" >&2

  local status=0
  relay "$@" || status=$?
  exit "$status"
}

main "$@"
