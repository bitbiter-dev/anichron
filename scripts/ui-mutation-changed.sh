#!/usr/bin/env bash
# Usage: scripts/ui-mutation-changed.sh [--base <ref>] [--pr <number>] [--all] [--print]
#
# The local UI mutation run: StrykerJS over the UI's mutation scope in
# incremental mode, from the baseline in src/Anichron.UI/reports/, or nothing
# when no UI file changed since the merge-base with <ref> (default
# origin/master). --all runs every mutant and writes a fresh baseline; --print
# prints the Stryker arguments instead of running them. What a run seeds, runs
# and records: Anichron.Tools.UiMutation.UiMutationCommand, whose every other
# command workflows call through `scripts/tools.sh ui-mutation`. See
# docs/mutation-testing.md, "The UI".
#
# Exit 0: nothing to mutate, printed, or the run passed. Exit 1: refused, or
# the tool did not build. Exit 2: usage, or no merge-base with <ref>.
# A signal's code: scripts/tools.sh. Otherwise StrykerJS's status.
set -euo pipefail

exec "$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/tools.sh" ui-mutation changed "$@"
