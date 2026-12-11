#!/usr/bin/env bash
# Usage: scripts/state-labels.sh
#
# Prints the state labels named in docs/agents/triage-labels.md, one per line:
# the label column of each table row whose cell is a single backticked name.
#
# Exit 0: printed. Exit 1: the document names none.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
labels_doc="$here/../docs/agents/triage-labels.md"

labels=$(awk -F'|' '
  function label(cell) { return cell ~ /^ *`[^` ]+` *$/ }
  /^\|/ {
    cell = label($3) ? $3 : label($2) ? $2 : ""
    gsub(/[ `]/, "", cell)
    if (cell != "") print cell
  }' "$labels_doc")
[ -n "$labels" ] || { echo "no state labels in $labels_doc" >&2; exit 1; }
printf '%s\n' "$labels"
