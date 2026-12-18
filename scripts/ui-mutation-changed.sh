#!/usr/bin/env bash
# Usage: scripts/ui-mutation-changed.sh [--base <ref>] [--pr <number>] [--all] [--print]
#        scripts/ui-mutation-changed.sh --setup | --fingerprint | --artifacts [--pr <number>]
#
# Runs StrykerJS over the UI's whole mutation scope (src/Anichron.UI) in
# incremental mode: a mutant whose code and covering tests are unchanged since
# the baseline (reports/stryker-incremental.json) keeps its recorded result.
# The commit the baseline was measured on sits next to it
# (reports/stryker-incremental.commit), with the fingerprint of the measurement
# setup its results hold (reports/stryker-incremental.setup).
#   - No UI file changed since the merge-base with <ref> (default
#     origin/master; committed, staged, unstaged, untracked, deleted): nothing
#     to mutate, exit 0.
#   - A local baseline whose commit is unknown is discarded. Without a local
#     baseline, one is seeded from master: the `incremental` artifact whose
#     commit is the newest ancestor of HEAD; without one, every mutant runs.
#     --pr seeds from that pull request's own newest run first, passed or
#     failed, unless it started before the newest weekly full run's baseline,
#     its setup fingerprint is not HEAD's, or it cannot be checked or fetched;
#     a run that writes no baseline then leaves none in reports/.
#   - Otherwise an incremental run, also when the measurement setup (printed
#     by --setup) changed since the baseline's commit: it says so, and the
#     master push re-measures every mutant.
# --all runs every mutant regardless and writes a fresh baseline.
# A run that writes the baseline records HEAD and its setup; the seed's commit
# and setup when the setup drifted since the seed; nothing when the setup
# differs from HEAD. It runs under the heavy lock (ui-mutation-stryker.sh).
#   --print        prints the Stryker arguments instead of running it.
#   --setup        prints the measurement setup's files.
#   --fingerprint  prints HEAD's setup fingerprint.
#   --artifacts    prints the artifact names, as name=value lines for
#                  $GITHUB_OUTPUT: incremental (master's baseline), pr (a
#                  passing PR run's file, by HEAD's tree), plan (a split
#                  run's plan), shard (a split run's shard, before its
#                  number) and, with a --pr other than 0, run (that PR's
#                  runs). Workflows and scripts take them from here.
# Exit 2: usage, or no merge-base with <ref>.
#
# The logic is Anichron.Tools.UiMutation (scripts/tools.sh ui-mutation). CI
# splits a pull request's run and a full sweep over jobs instead
# (.github/workflows/ui-mutation-split.yml). See docs/mutation-testing.md,
# "The UI".
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
case "${1-}" in
  --setup|--fingerprint|--artifacts) exec "$here/tools.sh" ui-mutation "${1#--}" "${@:2}" ;;
esac
exec "$here/ui-mutation-stryker.sh" changed "$@"
