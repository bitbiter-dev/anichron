#!/usr/bin/env bash
# Usage: scripts/arch-review-due.sh <threshold>
#
# Counts the first-parent commits on HEAD since the latest `refs/arch-review/*` ref,
# leaving out bot authors (`*[bot]`). At <threshold> or more, opens
# an "Architecture review due" issue labelled ready-for-agent and high-priority,
# or updates the count in the title of the one GitHub Actions already has open,
# never another account's of that title. Needs `gh`
# authenticated (GH_TOKEN in CI) and the refs fetched (as the workflow
# .github/workflows/arch-review-due.yml does). The review procedure is in
# .claude/docs/design-process.md, "Architecture review".
set -euo pipefail

if [ $# -ne 1 ]; then
  echo 'usage: scripts/arch-review-due.sh <threshold>' >&2
  exit 2
fi
threshold="$1"
title_prefix='Architecture review due'

marker=$(git for-each-ref --sort=-version:refname --count=1 --format='%(refname)' refs/arch-review/)
if [ -z "$marker" ]; then
  echo 'no refs/arch-review/* ref found; fetch them, or push one at the last reviewed commit' >&2
  exit 2
fi

last_review="${marker#refs/}"
count=$(git log --first-parent --format='%an' "$marker..HEAD" | grep -cv '\[bot\]$' || true)
title="$title_prefix ($count PRs since $last_review)"

if [ "$count" -lt "$threshold" ]; then
  echo "$count PRs since $last_review; a review is due at $threshold"
  exit 0
fi

open=$(gh issue list --state open --limit 1000 --json number,title,author \
  | jq -r --arg prefix "$title_prefix" '[.[] | select((.title | startswith($prefix)) and .author.login == "app/github-actions")][0].number // empty')

if [ -n "$open" ]; then
  gh issue edit "$open" --title "$title"
  echo "updated #$open: $title"
  exit 0
fi

gh issue create --title "$title" --label ready-for-agent --label high-priority --body-file - <<EOF
The title counts the PRs merged since \`$last_review\`, the last architecture review.

## What to build

The architecture review of \`$last_review..master\`, following "Architecture review" in \`.claude/docs/design-process.md\`: findings re-verified against master, filed as issues, placed next in the milestone orders, and the reviewed commit marked.

## First caller

The maintainer, who decides on the findings, and the next issues picked from the milestone orders.

## Design

Design: not needed because the review procedure is already defined in \`.claude/docs/design-process.md\`.
EOF
echo "opened: $title"
