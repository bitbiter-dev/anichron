#!/usr/bin/env bash
# Sourced by scripts/mutation-changed.sh and scripts/ui-mutation-changed.sh:
#   hand_over <key> [<argument>...]
#
# Hands a local mutation run over when the clone's git config names an
# executable (absolute path) in <key>: runs it with the arguments in the
# caller's place. Returns when <key> is unset or empty, for --print and
# --matrix, and with ANICHRON_MUTATION_HERE=1. The runner gets that variable, so
# calling the script again has the run done here.
#
# scripts/slots.sh shows the runner's runs once anichron.remoteSlots says how many
# go at once. The runner keeps them in the queue anichron-locks/remote.queue, in
# the format of Anichron.Tools.Processes.LockDirectory: a ticket, a .command and
# a .turn file each, changed only while it holds the lock on remote.lock.
# `scripts/slots.sh --skips-queue` says which go first.
#
# Exit: the runner's status, 126 or 127 when it cannot start; 1 when <key>
# cannot be read.
hand_over() {
  local key="$1" runner arg unset_status=1
  shift
  [ -z "${ANICHRON_MUTATION_HERE:-}" ] || return 0
  for arg in "$@"; do
    case "$arg" in
      --print|--matrix) return 0 ;;
    esac
  done
  runner=$(git config --type=path --get "$key") || [ $? -eq "$unset_status" ] || {
    echo "mutation-hand-over: cannot read $key from the git config" >&2
    exit 1
  }
  [ -n "$runner" ] || return 0
  export ANICHRON_MUTATION_HERE=1
  exec "$runner" "$@"
}
