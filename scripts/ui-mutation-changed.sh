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
#   - Otherwise an incremental run from the local baseline, or one seeded from
#     master or, with --pr, from that pull request's own runs (Seeder.cs). A
#     --pr run that writes no baseline leaves none in reports/.
#   - A measurement setup (printed by --setup) changed since the baseline's
#     commit is named, and still runs incrementally.
# --all runs every mutant regardless and writes a fresh baseline. What a run
# records with the baseline: Measurement.cs. It runs under the heavy lock
# (ui-mutation-stryker.sh).
#   --print        prints the Stryker arguments instead of running it.
#   --setup        prints the measurement setup: its files, then the lockfile
#                  with the test toolchain's packages.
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
