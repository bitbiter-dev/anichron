#!/usr/bin/env bash
# Usage: scripts/dod.sh context <pr> | apply <pr> | check
#
# The Definition of Done's tool (.claude/docs/definition-of-done.md), run in the
# current directory: the PR's worktree, or a checkout for `check`. It builds
# src/Anichron.Tools from the checkout this script is in, under the `dod-build`
# lock (scripts/with-lock.sh), so the dod-reviewer runs the main checkout's
# master, never the PR's code.
#
# context <pr>: everything the dod-reviewer decides from, in one print. It
#   refuses unless HEAD is the PR's head ("head mismatch: push first").
#   - mode: full prints the PR (title, body), each comment with its link, each
#     issue it closes with its comments, the changed paths, the rows to decide
#     with why each triggered and its rule sections read at the head, the diff
#     (whole up to a cap, else only the files that triggered a row), and a
#     draft `## Done`: the author's rows, then each triggered row left out
#     (claim —), with rulings and a current look applied.
#   - mode: delta, when the body's `Reviewed at` sha is an ancestor of HEAD:
#     the change since it as land.sh counts it (each commit that is neither a
#     merge nor on origin/master, and the remerge-diff of each merge the main
#     checkout's scripts/merge-review.sh --resolved names). It decides again
#     every row not DONE, every row the change triggers and every row newly
#     triggered, with those files' whole diffs; it carries every other row and
#     every ruled row, its evidence pinned once with @<sha7>. A change that
#     edits the DoD or its trigger table makes it a full review.
# apply <pr>: marks DONE each listed row a `## Ruling` comment names, citing
#   its link, and decides look-confirmed by the latest `## Look`: DONE while
#   its `Shown at` is an ancestor of HEAD and no change since (as above) touches
#   a path look-confirmed's `paths` match, else MISSING citing why. It writes
#   the body only when the block changed.
# check: at HEAD, fails when a gated row has no trigger entry, an entry has no
#   gated row or no area, the table is invalid or has no area `gate`, a gated
#   row's Rule pointer does not resolve, or a file in `gate` whose lines are
#   read (not `linesIgnored`) names a top-level file of scripts/ outside it.
#
# The trigger table, .claude/docs/dod-triggers.json:
#   - `areas`: name -> `paths` (regexes on changed paths) and `quiet` (paths
#     that trigger nothing by themselves).
#   - `rows`: gated row id -> `area`, and any of `always`, `inArea` (every path
#     of its area), `paths`, and `lines` (each a `pattern` on added or removed
#     lines, optionally only in `paths`).
#   - `linesIgnored`: paths whose lines no `lines` pattern reads.
#   - A path in no area triggers every gated row. A path that triggers none of
#     its area's rows, and is not `quiet`, triggers them all. A gated row with
#     no entry is always triggered. The table at the PR's base triggers too.
#
# A Rule pointer is read as the DoD writes it: sources split on `;`, each a
# path in backticks, CLAUDE.md, README.md or `ADR NNNN`; quoted names nest left
# to right, `"A" and "B"` are siblings, and a name matches the first heading or
# bold lead-in starting with it; `intro`, a script's `header`, or any other
# prose (the whole file).
#
# Exit: 0 done (apply: every row DONE); 1 refused or not done, the reason on
# stderr or the open rows on stdout; 2 usage.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
tool=$("$here/with-lock.sh" dod-build "$here/tools-build.sh")
exec dotnet "$tool" dod "$@"
