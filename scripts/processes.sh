# shellcheck shell=bash
# Sourced by scripts/with-lock.sh and scripts/tools-build.sh.
#
# A process is named <pid>@<start time in the C locale and UTC>, so a reused pid is
# another process.

# identity <pid>: its name; `<pid>@` when there is no such process.
identity() { printf '%s@%s' "$1" "$(LC_ALL=C TZ=UTC ps -o lstart= -p "$1" 2>/dev/null | tr -s ' ' _)"; }

# alive <name>: that process still runs.
alive() { [ "$(identity "${1%%@*}")" = "$1" ]; }

# relay <command> [args...]: runs the command and returns its status. TERM, HUP
# and INT go to the command, and relay returns only once it has exited.
relay() {
  local child status=0
  "$@" &
  child=$!
  trap 'kill -TERM "$child" 2>/dev/null || true' TERM HUP INT
  while kill -0 "$child" 2>/dev/null; do
    wait "$child" || true
  done
  wait "$child" || status=$?
  trap - TERM HUP INT
  return "$status"
}
