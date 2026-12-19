#!/usr/bin/env bash
# Usage: scripts/hands-on.sh [check]
#
# The hands-on wizard: runs the hands-on checks of tools/hands-on/checks.json
# (tools/hands-on/README.md) on one device against the running testbed
# (scripts/testbed.sh) and writes their report. How a run goes:
# Anichron.Tools.HandsOn.Wizard (src/Anichron.Tools), run by scripts/tools.sh.
#
# `check` validates the checks file.
#
# HANDS_ON_CHECKS, HANDS_ON_REPORTS and HANDS_ON_TESTBED override the checks
# file, the reports folder and testbed.sh, a relative path from the
# repository's root; HANDS_ON_TICK the timer's tick in seconds (default 1).
#
# Exit: 0 done or stopped; 1 an invalid checks file, a failed step or reset,
# or the tool did not build; 2 usage; 130 Ctrl-C, 143 TERM, 129 HUP.
set -euo pipefail

case "${1:-}" in
  -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
esac

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
cd "$here/.."
exec "$here/tools.sh" hands-on "$@"
