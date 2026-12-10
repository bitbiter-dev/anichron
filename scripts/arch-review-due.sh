#!/usr/bin/env bash
# Usage: scripts/arch-review-due.sh <threshold>
#
# Counts the first-parent commits on HEAD since the latest `arch-review/*` tag,
# leaving out bot authors (`*[bot]`). At <threshold> or more, opens
# an "Architecture review due" issue labelled ready-for-agent and high-priority,
# or updates the count in the title of the one already open. Needs `gh`
# authenticated (GH_TOKEN in CI) and the tags fetched. The review procedure is in
# .claude/docs/design-process.md, "Architecture review".
set -euo pipefail

if [ $# -ne 1 ]; then
  echo 'usage: scripts/arch-review-due.sh <threshold>' >&2
  exit 2
fi
threshold="$1"
title_prefix='Architecture review due'

tag=$(git tag --list 'arch-review/*' --sort=-refname | head -n 1)
if [ -z "$tag" ]; then
  echo 'no arch-review/* tag found; fetch tags, or tag the last reviewed commit' >&2
  exit 2
fi

count=$(git log --first-parent --format='%an' "$tag..HEAD" | grep -cv '\[bot\]$' || true)
title="$title_prefix ($count PRs since $tag)"

if [ "$count" -lt "$threshold" ]; then
  echo "$count PRs since $tag; a review is due at $threshold"
  exit 0
fi

open=$(gh issue list --state open --limit 1000 --json number,title \
  --jq "[.[] | select(.title | startswith(\"$title_prefix\"))][0].number // empty")

if [ -n "$open" ]; then
  gh issue edit "$open" --title "$title"
  echo "updated #$open: $title"
  exit 0
fi

gh issue create --title "$title" --label ready-for-agent --label high-priority --body-file - <<EOF
The title counts the PRs merged since \`$tag\`, the last architecture review.

## What to build

The architecture review of \`$tag..master\`, following "Architecture review" in \`.claude/docs/design-process.md\`: findings re-verified against master, filed as issues, placed next in the milestone orders, and the reviewed commit tagged.

## First caller

The maintainer, who decides on the findings, and the next issues picked from the milestone orders.

## Design

Design: not needed because the review procedure is already defined in \`.claude/docs/design-process.md\`.
EOF
echo "opened: $title"
