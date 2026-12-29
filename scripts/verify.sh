#!/usr/bin/env bash
# Usage: scripts/verify.sh
#        scripts/verify.sh <check> [--fix] [<target>...] [-- <flag>...]
#
# Verifies the checkout this script lies in: the one way an agent starts a
# build, a test, a formatter, a linter or a guard. scripts/verification.json
# lists the checks, the slot each waits for, and the files that select them.
#
# Without a check, runs every one that the change since origin/master selects,
# uncommitted and untracked files included, side by side as far as slots are
# free, and ends with the failures. With one, runs that, on its targets (files
# or folders from the caller's directory, or test projects) and with its
# command's own flags. --fix repairs, not judges.
# How a run goes: Anichron.Tools.Verification (src/Anichron.Tools).
#
# Slots: git config anichron.lightSlots and anichron.heavySlots.
#
# Exit 0: passed. Exit 1: a check failed, or a changed file is in no area.
# Exit 2: usage, or no merge-base. A named check: its command's exit code.
set -euo pipefail

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)
case "${1:-}" in
  -h|--help) sed -n '2,19p' "${BASH_SOURCE[0]}" | sed 's/^# \{0,1\}//'; exit 0 ;;
esac
exec "$root/scripts/tools.sh" verify "$root" "$@"
