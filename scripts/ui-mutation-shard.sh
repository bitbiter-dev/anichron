#!/usr/bin/env bash
# Usage: scripts/ui-mutation-shard.sh <shard> <plan>
#
# Runs shard <shard> of a plan from `scripts/tools.sh ui-mutation plan`, on
# the baseline as it is in reports/, its commit unknown or not; a `full`
# plan's shard drops any baseline and runs every mutant. Each shard after
# the first runs on exactly its files of the plan's `split`, shard 1 on the
# mutate list without every other shard's, a single shard on the list. The
# only run that narrows StrykerJS, to whole files; what it refuses:
# ShardPlan.cs.
# A run that writes no baseline leaves none and exits with Stryker's status;
# one that writes it exits 0, since the merged report is the gate
# (`scripts/tools.sh ui-mutation merge`).
#
# The logic is Anichron.Tools.UiMutation. See docs/mutation-testing.md,
# "The UI".
set -euo pipefail

[ "$#" -eq 2 ] || { echo 'usage: scripts/ui-mutation-shard.sh <shard> <plan>' >&2; exit 2; }
exec "$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)/ui-mutation-stryker.sh" shard "$@"
