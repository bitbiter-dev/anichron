#!/usr/bin/env bash
# Fixture-driven tests for mutation-report.sh. Run: scripts/mutation-report.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/mutation-report.sh"
fixtures="$here/fixtures"

# Asserts a non-zero exit AND that the message explains which failure it was.
# Exit status alone is too weak: a usage error also exits non-zero, so every
# one of these would pass against a script that simply rejected its arguments.

echo "merge"

merge_dir=$(mktemp -d "${TMPDIR:-/tmp}/mutation-report-merge.XXXXXXXX")
trap 'rm -rf "$merge_dir"' EXIT
core="$fixtures/merge/core.json"
worker="$fixtures/merge/worker.json"
variant() { jq "$2" "$core" > "$merge_dir/$1.json"; printf '%s' "$merge_dir/$1.json"; }

out=$("$script" merge "$core" "$worker")
assert_eq "keeps every source file of every report" \
  '/repo/src/Core/Queue.cs /repo/src/Worker/Executor.cs' "$(echo "$out" | jq -r '.files | keys | join(" ")')"
assert_eq "prefixes mutant ids with the report's position, so per-project ids cannot collide" \
  '1.7 1.8 2.7' "$(echo "$out" | jq -r '[.files[].mutants[].id] | join(" ")')"
assert_eq "joins a test file's tests across reports, once per id" \
  't-exec t-shared' "$(echo "$out" | jq -r '.testFiles["/repo/src/Worker.Tests.Unit/SharedTests.cs"].tests | map(.id) | sort | join(" ")')"
assert_eq "keeps test files only one report has" \
  't-queue' "$(echo "$out" | jq -r '.testFiles["/repo/src/Core.Tests.Unit/QueueTests.cs"].tests | map(.id) | join(" ")')"
assert_eq "keeps the schema version and thresholds" \
  '2 100 100' "$(echo "$out" | jq -r '"\(.schemaVersion) \(.thresholds.high) \(.thresholds.low)"')"
assert_eq "the project root is the deepest folder every report's root is in" \
  '/repo/src' "$(echo "$out" | jq -r '.projectRoot')"
assert_eq "a root that only shares a name prefix is not a common folder" \
  '/repo/src' "$("$script" merge "$(variant app '.projectRoot = "/repo/src/App"')" "$(jq '.projectRoot = "/repo/src/Application"' "$worker" > "$merge_dir/application.json"; printf '%s' "$merge_dir/application.json")" | jq -r '.projectRoot')"
assert_eq "a single report keeps its own project root" \
  '/repo/src/Core' "$("$script" merge "$core" | jq -r '.projectRoot')"
echo "$out" > "$merge_dir/merged.json"
assert_eq "the merged report tallies as the sum: 2 detected of 3" \
  '2 3' "$("$script" tally "$merge_dir/merged.json" | jq -r '"\(.detected) \(.total)"')"
assert_eq "a single report merges to itself, ids prefixed" \
  '1.7 1.8' "$("$script" merge "$core" | jq -r '[.files[].mutants[].id] | join(" ")')"

assert_fails "refuses a source file tested in two reports" \
  'Core/Queue.cs is tested in more than one report' "$script" merge "$core" "$core"
ignored=$(variant ignored '.files[].mutants[].status = "Ignored"')
assert_eq "a file in two reports comes from the one that tested it" \
  '2.7:Killed 2.8:Survived' \
  "$("$script" merge "$ignored" "$core" | jq -r '[.files[].mutants[] | "\(.id):\(.status)"] | join(" ")')"
assert_eq "a file no report tested comes from the first" \
  '1.7:Ignored 1.8:Ignored' \
  "$("$script" merge "$ignored" "$ignored" | jq -r '[.files[].mutants[] | "\(.id):\(.status)"] | join(" ")')"
uncompiled=$(variant uncompiled '.files[].mutants[0].status = "CompileError" | .files[].mutants[1].status = "Ignored"')
assert_eq "a mutant that failed to compile was not tested" \
  '1.7:CompileError 1.8:Ignored' \
  "$("$script" merge "$uncompiled" "$uncompiled" | jq -r '[.files[].mutants[] | "\(.id):\(.status)"] | join(" ")')"
assert_fails "refuses a test id with two names" \
  'test id t-shared has more than one name' \
  "$script" merge "$(variant renamed '.files = {} | .testFiles["/repo/src/Worker.Tests.Unit/SharedTests.cs"].tests[0].name = "Other"')" "$worker"
assert_fails "refuses differing schema versions" \
  'schema versions differ' \
  "$script" merge "$(variant v3 '.files = {} | .schemaVersion = "3"')" "$worker"
assert_fails "refuses an unknown schema version, even when all agree" \
  'unknown schema version 3' "$script" merge "$(variant only-v3 '.schemaVersion = "3"')"
assert_fails "refuses differing thresholds" \
  'thresholds differ' \
  "$script" merge "$(variant lower '.files = {} | .thresholds.low = 80')" "$worker"
assert_fails "refuses a report that does not exist" \
  'report not found' "$script" merge "$core" "$merge_dir/missing.json"
assert_fails "needs at least one report" 'usage' "$script" merge

echo "badge"

out=$("$script" badge "$fixtures/passing.json")
assert_eq "reports the score for 3 killed of 4 detectable" '75' "$(echo "$out" | jq -r '.message' | tr -d '%')"
assert_eq "75 sits between low 42 and high 80, so yellow" 'yellow' "$(echo "$out" | jq -r '.color')"
assert_eq "emits the shields.io endpoint schema version" '1' "$(echo "$out" | jq -r '.schemaVersion')"
assert_eq "labels the badge" 'mutation' "$(echo "$out" | jq -r '.label')"

out=$("$script" badge "$fixtures/below-break.json")
assert_eq "1 killed of 10 detectable is 10%" '10' "$(echo "$out" | jq -r '.message' | tr -d '%')"
assert_eq "10 is under low 42, so red" 'red' "$(echo "$out" | jq -r '.color')"

out=$("$script" badge "$fixtures/above-high.json")
assert_eq "timeouts count as detected; ignored and compile errors do not" '90' "$(echo "$out" | jq -r '.message' | tr -d '%')"
assert_eq "90 is at or over high 80, so brightgreen" 'brightgreen' "$(echo "$out" | jq -r '.color')"

# Band edges are inclusive at the bottom of each band. Asserted because the
# script's own >= comparisons are exactly what a mutation would flip.
out=$("$script" badge "$fixtures/exactly-high.json")
assert_eq "a score exactly at high is 80%" '80' "$(echo "$out" | jq -r '.message' | tr -d '%')"
assert_eq "exactly high counts as brightgreen, not yellow" 'brightgreen' "$(echo "$out" | jq -r '.color')"

out=$("$script" badge "$fixtures/exactly-low.json")
assert_eq "a score exactly at that report's low is 40%" '40' "$(echo "$out" | jq -r '.message' | tr -d '%')"
assert_eq "exactly low counts as yellow, not red" 'yellow' "$(echo "$out" | jq -r '.color')"

echo
echo "tally"

# The divergence job (#184) needs BOTH counts and scores in its job summary.
# Doing that with an inline jq in the workflow would duplicate the tally, which
# is the one thing this script exists to prevent — the "measured nothing" guard
# has to sit on every path that reports a number.
out=$("$script" tally "$fixtures/passing.json")
assert_eq 'reports the detected count' '3' "$(echo "$out" | jq -r '.detected')"
assert_eq 'reports the detectable total' '4' "$(echo "$out" | jq -r '.total')"
assert_eq 'reports the score alongside them' '75' "$(echo "$out" | jq -r '.score')"

out=$("$script" tally "$fixtures/below-break.json")
assert_eq 'tally agrees with badge on 1 of 10' '10' "$(echo "$out" | jq -r '.score')"
assert_eq 'and on the count' '1' "$(echo "$out" | jq -r '.detected')"

# Timeouts count as detected, ignored and compile errors are excluded — the same
# arithmetic badge uses, because both go through TALLY.
out=$("$script" tally "$fixtures/above-high.json")
assert_eq 'timeouts count as detected here too' '90' "$(echo "$out" | jq -r '.score')"

# Unlike badge, tally needs no thresholds: it reports a measurement, not a
# colour. A report with no thresholds is still a valid thing to count.
#
# Asserting the VALUE, not just $?: an exit-status-only assertion here would
# pass if tally emitted nothing at all, which is the failure this would most
# plausibly have.
out=$("$script" tally "$fixtures/no-thresholds.json")
assert_eq 'a report with no thresholds can still be tallied' '50' "$(echo "$out" | jq -r '.score')"
assert_eq 'and still reports its counts' '1' "$(echo "$out" | jq -r '.detected')"
assert_fails 'where badge refuses the same report' 'no usable thresholds' "$script" badge "$fixtures/no-thresholds.json"

echo
echo "compare"

if out=$("$script" compare "$fixtures/divergent-a.json" "$fixtures/divergent-a.json" 2>&1); then
  pass "identical reports agree, so exit 0"
else
  fail "identical reports agree, so exit 0" 'exit 0' "exit $? — $out"
fi

# divergent-a and divergent-b both have 10 mutants with Killed+Survived = 10;
# only the split differs (8/2 vs 5/5). That is the shape of the upstream defect.
if out=$("$script" compare "$fixtures/divergent-a.json" "$fixtures/divergent-b.json" 2>&1); then
  fail "a moved kill split is caught even though the total is unchanged" 'non-zero exit' "exit 0 — $out"
else
  pass "a moved kill split is caught even though the total is unchanged"
fi
assert_contains "names the first detected count" '8' "$out"
assert_contains "names the second detected count" '5' "$out"

compare_dir=$(mktemp -d "${TMPDIR:-/tmp}/mutation-report-compare.XXXXXXXX")
status_of_1() { jq --arg s "$1" '.files["Example.cs"].mutants[0].status = $s' "$fixtures/divergent-a.json" > "$compare_dir/$2.json"; }
status_of_1 RuntimeError crashed
status_of_1 Timeout timed-out
status_of_1 Survived survived

if out=$("$script" compare "$compare_dir/crashed.json" "$compare_dir/timed-out.json" 2>&1); then
  pass "a mutant valid in only one run is left out of both counts"
else
  fail "a mutant valid in only one run is left out of both counts" 'exit 0' "exit $? — $out"
fi
assert_contains "names the mutant it left out" 'Example.cs#1 (RuntimeError vs Timeout)' "$out"
assert_contains "counts the shared valid mutants" 'detected counts agree: 7' "$out"

if out=$("$script" compare "$compare_dir/timed-out.json" "$compare_dir/survived.json" 2>&1); then
  fail "a detected mutant that survives in the other run is caught" 'non-zero exit' "exit 0 — $out"
else
  pass "a detected mutant that survives in the other run is caught"
fi

jq '.files["Other.cs"] = .files["Example.cs"] | del(.files["Example.cs"])' "$fixtures/divergent-a.json" > "$compare_dir/other.json"
assert_fails "compare refuses reports of different code" 'mutate different code' "$script" compare "$fixtures/divergent-a.json" "$compare_dir/other.json"
rm -rf "$compare_dir"

echo
echo "failing loudly"

assert_fails "a missing report is named, not silently scored" 'report not found' "$script" badge "$fixtures/does-not-exist.json"
assert_fails "malformed JSON is reported as a parse failure" 'parse error' "$script" badge "$fixtures/malformed.json"
assert_fails "an undetectable report is explained in operator terms" 'no detectable mutants' "$script" badge "$fixtures/nothing-detectable.json"
assert_fails "compare names a missing report" 'report not found' "$script" compare "$fixtures/passing.json" "$fixtures/does-not-exist.json"
assert_fails "compare reports malformed JSON as a parse failure" 'parse error' "$script" compare "$fixtures/passing.json" "$fixtures/malformed.json"
# Two runs that both measured nothing would otherwise "agree" and pass the gate —
# the most likely way a compromised measurement looks healthy.
assert_fails "compare refuses two reports that detected nothing" 'no detectable mutants' "$script" compare "$fixtures/nothing-detectable.json" "$fixtures/nothing-detectable.json"
assert_fails "compare refuses one report that detected nothing" 'no detectable mutants' "$script" compare "$fixtures/passing.json" "$fixtures/nothing-detectable.json"
assert_fails "no subcommand prints usage" 'usage:' "$script"
assert_fails "badge with no report path prints usage" 'usage:' "$script" badge
assert_fails "badge with too many paths prints usage" 'usage:' "$script" badge "$fixtures/passing.json" "$fixtures/passing.json"
assert_fails "compare with only one report prints usage" 'usage:' "$script" compare "$fixtures/passing.json"
assert_fails "a report with no thresholds cannot be coloured" 'no usable thresholds' "$script" badge "$fixtures/no-thresholds.json"
assert_fails "a partial thresholds object cannot be coloured" 'no usable thresholds' "$script" badge "$fixtures/partial-thresholds.json"
# Pending mutants are dropped from the denominator, so an interrupted run would
# score better than reality — 2 killed of 2 completed reads as 100%.
assert_fails "an unfinished run is refused rather than flattered" 'did not finish' "$script" badge "$fixtures/unfinished.json"
assert_fails "compare refuses an unfinished run" 'did not finish' "$script" compare "$fixtures/passing.json" "$fixtures/unfinished.json"
assert_fails "tally refuses an unfinished run" 'did not finish' "$script" tally "$fixtures/unfinished.json"
assert_fails "tally refuses a run that detected nothing detectable" 'no detectable mutants' "$script" tally "$fixtures/nothing-detectable.json"
assert_fails "tally with no report path prints usage" 'usage:' "$script" tally
assert_fails "tally with two report paths prints usage" 'usage:' "$script" tally "$fixtures/passing.json" "$fixtures/passing.json"
assert_fails "tally of a missing file says so" 'report not found' "$script" tally "$fixtures/no-such-file.json"

echo
echo "merge-parts"

parts="$merge_dir/parts" out="$merge_dir/out"
part() {
  mkdir -p "$parts/mutation-part-$1"
  cp "$2" "$parts/mutation-part-$1/mutation-report.json"
}
plan='[{"name":"Anichron.Core"},{"name":"Anichron.Worker"}]'

assert_exit 'an empty plan fails' 1 'No mutation target list' "$script" merge-parts '' "$parts" "$out"
assert_exit 'a plan listing no project fails' 1 'No mutation target list' "$script" merge-parts '[]' "$parts" "$out"
assert_exit 'a plan that is not JSON fails' 1 'No mutation target list' "$script" merge-parts 'not json' "$parts" "$out"
assert_exit 'merge-parts with a missing argument prints usage' 2 'usage:' "$script" merge-parts "$plan" "$parts"

part Anichron.Core "$core"
assert_exit 'a project without a report fails, naming it' 1 'No mutation report from: Anichron.Worker' \
  "$script" merge-parts "$plan" "$parts" "$out"
assert_eq 'a refused merge writes no report' 'no' "$([ -e "$out/mutation-report.json" ] && echo yes || echo no)"
assert_exit 'every missing project is named' 1 'No mutation report from: Anichron.Api Anichron.Worker' \
  "$script" merge-parts '[{"name":"Anichron.Api"},{"name":"Anichron.Core"},{"name":"Anichron.Worker"}]' "$parts" "$out"

part Anichron.Worker "$worker"
assert_exit 'every report present merges' 0 '' "$script" merge-parts "$plan" "$parts" "$out"
assert_eq 'the merged report is the merge of the parts' \
  "$("$script" merge "$core" "$worker")" "$(cat "$out/mutation-report.json")"
assert_eq 'the viewer is copied beside it' 'yes' \
  "$(cmp -s "$here/mutation-viewer.html" "$out/mutation-report.html" && echo yes || echo no)"

rm -rf "$out"
echo '{}' > "$parts/mutation-part-Anichron.Worker/mutation-report.json"
assert_exit 'a merge refused fails' 1 '' "$script" merge-parts "$plan" "$parts" "$out"
assert_eq 'and leaves nothing behind' '' "$(ls "$out")"

single="$merge_dir/single" out="$merge_dir/single-out"
mkdir -p "$single"
cp "$core" "$single/mutation-report.json"
assert_exit 'a one-project plan reads its report from the parts folder itself' 0 '' \
  "$script" merge-parts '[{"name":"Anichron.Core (changed tests)"}]' "$single" "$out"
assert_eq 'and merges it alone' "$("$script" merge "$core")" "$(cat "$out/mutation-report.json")"
rm -rf "$single" "$out"
mkdir -p "$single"
assert_exit 'a one-project plan with no report there names the project' 1 'No mutation report from: Anichron.Core' \
  "$script" merge-parts '[{"name":"Anichron.Core"}]' "$single" "$out"
cp "$core" "$single/mutation-report.json"
assert_exit 'a report in the parts folder itself counts for no project of a larger plan' 1 \
  'No mutation report from: Anichron.Core Anichron.Worker' "$script" merge-parts "$plan" "$single" "$out"

echo
echo "gate"

gate() {
  local label="$1" statuses="$2" want_status="$3" needle="$4" report="$merge_dir/gate.json"
  jq -n --argjson statuses "$statuses" \
    '{schemaVersion: "1.0", thresholds: {high: 100, low: 100, break: 100},
      files: {"src/a.ts": {mutants: [$statuses[] | {status: .}]}}}' > "$report"
  assert_exit "$label" "$want_status" "$needle" "$script" gate "$report"
}
gate 'the gate passes a report with every mutant detected' '["Killed","Timeout","Ignored"]' 0 'Mutation score: 100% (2 of 2 detected)'
gate 'the gate fails a survivor' '["Killed","Survived"]' 1 'below the break threshold, 100%'
gate 'the gate fails a mutant without coverage' '["Killed","NoCoverage"]' 1 'below the break threshold'
gate 'the gate refuses a run left pending' '["Killed","Pending"]' 1 'pending'
jq '.thresholds.break = 50' "$merge_dir/gate.json" > "$merge_dir/gate-50.json"
jq '.files["src/a.ts"].mutants = [{status: "Killed"}, {status: "Survived"}]' "$merge_dir/gate-50.json" > "$merge_dir/half.json"
assert_exit 'the floor is the report'\''s own break threshold' 0 'Mutation score: 50% (1 of 2 detected)' "$script" gate "$merge_dir/half.json"
jq '.files["src/a.ts"].mutants += [{status: "Survived"}]' "$merge_dir/half.json" > "$merge_dir/third.json"
assert_exit 'and a score just under it fails' 1 'below the break threshold, 50%' "$script" gate "$merge_dir/third.json"
jq '.thresholds.break = 100 | .files["src/a.ts"].mutants = ([range(20000) | {status: "Killed"}] + [{status: "Survived"}])' "$merge_dir/half.json" > "$merge_dir/one-survivor.json"
assert_exit 'one survivor among many fails 100, though its score rounds to 100' 1 'below the break threshold, 100%' "$script" gate "$merge_dir/one-survivor.json"
jq 'del(.thresholds.break)' "$merge_dir/half.json" > "$merge_dir/no-break.json"
assert_exit 'a report without a break threshold is refused' 1 'no usable thresholds.break' "$script" gate "$merge_dir/no-break.json"
assert_exit 'gate with no report prints usage' 2 'usage:' "$script" gate

finish_tests
