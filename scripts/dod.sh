#!/usr/bin/env bash
# Usage: scripts/dod.sh context <pr> | apply <pr> | check
#
# The Definition of Done's tool (.claude/docs/definition-of-done.md), run in the
# current directory: the PR's worktree, or a checkout for `check`. It builds
# src/Anichron.Tools from the checkout this script is in (scripts/tools.sh), so
# the dod-reviewer runs the main checkout's master, never the PR's code.
#
# context <pr>: everything the dod-reviewer decides from, in one print; it
#   refuses unless HEAD is the PR's head (Anichron.Tools.Dod.Context).
# apply <pr>: applies the PR's rulings and current look to its `## Done`
#   (Anichron.Tools.Dod.Apply).
# check: the gated rows, the trigger table (its format:
#   .claude/docs/definition-of-done.md, "Triggers"), the Rule pointers
#   (Anichron.Tools.Dod.RulePointer) and the `gate` area's scripts agree in
#   the working tree (Anichron.Tools.Dod.Check).
#
# Exit: 0 done (apply: every row DONE); 1 refused or not done, the reason on
# stderr or the open rows on stdout; 2 usage; a signal's code
# (scripts/tools.sh).
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
exec "$here/tools.sh" dod "$@"
