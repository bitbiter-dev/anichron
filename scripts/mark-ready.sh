#!/usr/bin/env bash
# Usage: scripts/mark-ready.sh <issue> [gh issue edit option...]
#
# Moves an issue to `ready-for-agent` and waits for the bot's verdict. First
# checks the body with scripts/issue-readiness.sh and stops on a missing part,
# before any label changes. Then swaps the issue's other state labels
# (scripts/state-labels.sh) for `ready-for-agent`, taken off first if present
# so the bot runs again, passing the extra options to `gh issue edit` (a
# release label: `--add-label alpha`), and waits until every `Issue readiness`
# run on the issue since the relabel has finished. Polls every
# MARK_READY_INTERVAL seconds (default 5), at most MARK_READY_POLLS times
# (default 120). Needs `gh` authenticated.
#
# Exit 0: the issue kept `ready-for-agent`. Exit 1: a part is missing, the bot
# moved the issue back (its comment is printed), or no run finished in time.
# Exit 2: usage.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
workflow='issue-readiness.yml'
ready='ready-for-agent'

case "${1:-}" in
  '' | -*) echo 'usage: mark-ready.sh <issue> [gh issue edit option...]' >&2; exit 2 ;;
esac
number="$1"
shift
interval="${MARK_READY_INTERVAL:-5}"
polls="${MARK_READY_POLLS:-120}"

issue=$(gh issue view "$number" --json number,title,labels,body,comments)
title=$(jq -r .title <<<"$issue")

if ! missing=$(jq --arg ready "$ready" '.labels += [{name: $ready}]' <<<"$issue" | "$here/issue-readiness.sh"); then
  echo "#$number is missing parts; no label changed:" >&2
  printf '%s\n' "$missing" | sed 's/^/- /' >&2
  exit 1
fi

states=$("$here/state-labels.sh")
edit=(--add-label "$ready")
while IFS= read -r label; do
  [ "$label" = "$ready" ] || ! grep -qxF -- "$label" <<<"$states" || edit+=(--remove-label "$label")
done < <(jq -r '.labels[].name' <<<"$issue")
if jq -e --arg ready "$ready" 'any(.labels[]; .name == $ready)' <<<"$issue" >/dev/null; then
  gh issue edit "$number" --remove-label "$ready" >/dev/null
fi
gh issue edit "$number" "${edit[@]}" "$@" >/dev/null

labelled=$(gh api "repos/{owner}/{repo}/issues/$number/events?per_page=100" --paginate \
  | jq -rs --arg ready "$ready" '[.[][] | select(.event == "labeled" and .label.name == $ready)] | last | .created_at // empty')
[ -n "$labelled" ] || { echo "#$number has no ready-for-agent label event" >&2; exit 1; }

echo "#$number labelled $ready; waiting for the Issue readiness run" >&2
finished=false
for ((poll = 1; poll <= polls; poll++)); do
  runs=$(gh api "repos/{owner}/{repo}/actions/workflows/$workflow/runs?created=>=$labelled&per_page=100" \
    | jq --arg title "$title" '[.workflow_runs[] | select(.display_title == $title)]')
  if jq -e 'length > 0 and all(.status == "completed")' <<<"$runs" >/dev/null; then
    finished=true
    break
  fi
  [ "$poll" -eq "$polls" ] || sleep "$interval"
done
$finished || { echo "no Issue readiness run on #$number finished; check the issue before reporting it ready" >&2; exit 1; }

after=$(gh issue view "$number" --json labels,comments)
if jq -e --arg ready "$ready" 'any(.labels[]; .name == $ready)' <<<"$after" >/dev/null; then
  echo "#$number is $ready"
  exit 0
fi
echo "the bot moved #$number back; fix the body and run mark-ready.sh again:" >&2
jq -r '.comments | last | .body // ""' <<<"$after" >&2
exit 1
