#!/usr/bin/env bash
# Usage: scripts/ui-mutation-changed.sh [--base <ref>] [--pr <number>] [--all] [--print]
#
# The local UI mutation run: StrykerJS over the UI's mutation scope in
# incremental mode, from the baseline in src/Anichron.UI/reports/, or nothing
# when no UI file changed since the merge-base with <ref> (default
# origin/master). --all runs every mutant and writes a fresh baseline; --print
# prints the Stryker arguments instead of running them. --red is for a master
# push only: its run starts from the red baseline (GLOSSARY.md). What a run seeds, runs
# and records: Anichron.Tools.UiMutation.UiMutationCommand, whose every other
# command workflows call through `scripts/tools.sh ui-mutation`. See
# docs/mutation-testing.md, "The UI".
#
# Exit 0: nothing to mutate, printed, or the run passed. Exit 1: refused, an
# unreadable runner setting, or the tool did not build. Exit 2: usage, or no merge-base with <ref>.
# A signal's code: scripts/tools.sh. Otherwise StrykerJS's status, or a
# handed-over run's.
#
# A clone's git config anichron.uiMutationRunner can hand the run over
# (scripts/mutation-hand-over.sh).
set -euo pipefail

for arg in "$@"; do
  case "$arg" in
    -h|--help) sed -n '2,/^set -euo/{/^set -euo/d;s/^# \{0,1\}//;p;}' "$0"; exit 0 ;;
  esac
done

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/mutation-hand-over.sh"
hand_over anichron.uiMutationRunner "$@"
exec "$here/tools.sh" ui-mutation changed "$@"
