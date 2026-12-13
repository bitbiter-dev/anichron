#!/usr/bin/env bash
# Tests for state-labels.sh. Run: scripts/state-labels.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
failures=0

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }

# The script runs from a copy, so the document it reads is $work/docs/agents/triage-labels.md.
mkdir -p "$work/scripts" "$work/docs/agents"
cp "$here/state-labels.sh" "$work/scripts/state-labels.sh"
doc="$work/docs/agents/triage-labels.md"

# assert_labels <label> <expected status> <expected output>: runs the copy on $doc.
assert_labels() {
  local out status
  out=$("$work/scripts/state-labels.sh" 2>&1); status=$?
  if [ "$status" -eq "$2" ] && [ "$out" = "$3" ]; then
    pass "$1"
  else
    fail "$1" "exit $2 with: $3" "exit $status with: $out"
  fi
}

echo "the document in the repo"

cp "$here/../docs/agents/triage-labels.md" "$doc"
out=$("$work/scripts/state-labels.sh" 2>&1); status=$?
for label in needs-triage needs-info ready-for-agent ready-for-human wontfix needs-design; do
  if [ "$status" -eq 0 ] && grep -qx -- "$label" <<<"$out"; then
    pass "it names $label"
  else
    fail "it names $label" "$label among the labels" "exit $status with: $out"
  fi
done

echo "the tables it reads"

cat > "$doc" <<'DOC'
| Label in the skills | Label in our tracker | Meaning |
| ------------------- | -------------------- | ------- |
| `needs-triage`      | `to-triage`          | Ours differs from the skill's |
| `wontfix`           | `wontfix`            | Will not be actioned |

| Label          | Meaning |
| -------------- | ------- |
| `needs-design` | Needs a note, `in prose` |
| two words      | Not a label |
| `a b`          | Not a label either |

A paragraph naming `alpha` is no table.
DOC
assert_labels 'it takes our tracker column of a mapping, and the label column of a list' 0 $'to-triage\nwontfix\nneeds-design'

printf '# Triage labels\n\nNo table.\n' > "$doc"
assert_labels 'a document naming none fails' 1 "no state labels in $work/scripts/../docs/agents/triage-labels.md"

echo
if [ "$failures" -eq 0 ]; then
  echo 'all state-labels tests passed'
else
  echo "$failures state-labels test(s) failed"
  exit 1
fi
