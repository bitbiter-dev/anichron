#!/usr/bin/env bash
# Tests for state-labels.sh. Run: scripts/verify.sh script-tests scripts/state-labels.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# The script runs from a copy, so the document it reads is $work/docs/agents/triage-labels.md.
mkdir -p "$work/scripts" "$work/docs/agents"
cp "$here/state-labels.sh" "$work/scripts/state-labels.sh"
doc="$work/docs/agents/triage-labels.md"

# assert_labels <label> <expected status> <expected output>: runs the copy on $doc.
assert_labels() { assert_output "$1" "$2" "$3" "$work/scripts/state-labels.sh"; }

echo "the document in the repo"

cp "$here/../docs/agents/triage-labels.md" "$doc"
assert_labels 'it names the states alone, no release label' 0 \
  $'needs-triage\nneeds-info\nready-for-agent\nready-for-human\nwontfix\nneeds-design'

echo "the tables it reads"

cat > "$doc" <<'DOC'
| Label in the skills | Label in our tracker | Meaning |
| ------------------- | -------------------- | ------- |
| `needs-triage`      | `to-triage`          | Ours differs from the skill's |
| `wontfix`           | `wontfix`            | Will not be actioned |

## Repo-specific states

| Label          | Meaning |
| -------------- | ------- |
| `needs-design` | Needs a note, `in prose` |
| two words      | Not a label |
| `a b`          | Not a label either |

A paragraph naming `alpha` is no table.

## Other labels

| Label   | Gates |
| ------- | ----- |
| `alpha` | `beta` |
DOC
assert_labels 'it takes our tracker column of a mapping, and the label column of the repo-specific states' 0 $'to-triage\nwontfix\nneeds-design'

printf '# Triage labels\n\nNo table.\n' > "$doc"
assert_labels 'a document naming none fails' 1 "no state labels in $work/scripts/../docs/agents/triage-labels.md"

finish_tests
