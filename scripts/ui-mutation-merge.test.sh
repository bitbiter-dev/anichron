#!/usr/bin/env bash
# Tests for ui-mutation-merge.sh. Run: scripts/ui-mutation-merge.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
script="$here/ui-mutation-merge.sh"
failures=0

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }

work=$(mktemp -d "${TMPDIR:-/tmp}/ui-mutation-merge-test.XXXXXXXX") \
  || { echo 'could not create a temp dir' >&2; exit 1; }
trap 'rm -rf "$work"' EXIT

config='["src/**/*.ts","!src/**/*.test.ts"]'

# A case's directory: the plan, and each shard's files as CI downloads them.
# Shard 1 ran on everything but src/b.ts and carries the baseline's src/b.ts;
# shard 2 ran on src/b.ts alone and carries the baseline's src/a.ts and
# src/c.ts. The two runs numbered the same tests differently.
fixture() {
  local dir="$work/$1"
  mkdir -p "$dir/shards/ui-mutation-shard-1" "$dir/shards/ui-mutation-shard-2" "$dir/out"
  jq -n --argjson mutate "$config" \
    '{shards: [{shard: 1}, {shard: 2}], mutate: $mutate, split: ["src/b.ts"]}' > "$dir/plan.json"
  jq -n --argjson mutate "$config" '{
    schemaVersion: "1.0",
    config: {mutate: ($mutate + ["!src/b.ts"])},
    files: {
      "src/a.ts": {language: "typescript", source: "a", mutants: [
        {id: "0", status: "Killed", killedBy: ["0"], coveredBy: ["0", "1"]},
        {id: "1", status: "Killed", killedBy: ["1"], coveredBy: ["1"]}]},
      "src/b.ts": {language: "typescript", source: "b", mutants: [
        {id: "9", status: "Survived", statusReason: "carried", coveredBy: []}]},
      "src/c.ts": {language: "typescript", source: "c", mutants: [
        {id: "2", status: "NoCoverage"}]}
    },
    testFiles: {
      "src/a.test.ts": {tests: [
        {id: "0", name: "a one", location: {start: {line: 3, column: 3}}},
        {id: "1", name: "a two", location: {start: {line: 7, column: 3}}}]},
      "src/b.test.ts": {tests: [
        {id: "2", name: "b one", location: {start: {line: 2, column: 3}}},
        {id: "3", name: "b one", location: {start: {line: 9, column: 3}}}]}
    }
  }' > "$dir/shards/ui-mutation-shard-1/stryker-incremental.json"
  jq -n '{
    schemaVersion: "1.0",
    config: {mutate: ["src/b.ts"]},
    files: {
      "src/a.ts": {language: "typescript", source: "a", mutants: [
        {id: "0", status: "Survived", statusReason: "carried", coveredBy: []}]},
      "src/b.ts": {language: "typescript", source: "b", mutants: [
        {id: "0", status: "Killed", killedBy: ["0"], coveredBy: ["0", "2"]},
        {id: "1", status: "Killed", killedBy: ["3"], coveredBy: ["3"]},
        {id: "2", status: "Timeout", static: true}]},
      "src/c.ts": {language: "typescript", source: "c", mutants: [
        {id: "0", status: "Survived", statusReason: "carried"}]}
    },
    testFiles: {
      "src/b.test.ts": {tests: [
        {id: "0", name: "b one", location: {start: {line: 2, column: 3}}},
        {id: "3", name: "b one", location: {start: {line: 9, column: 3}}}]},
      "src/a.test.ts": {tests: [
        {id: "1", name: "a two", location: {start: {line: 7, column: 3}}},
        {id: "2", name: "a one", location: {start: {line: 3, column: 3}}}]}
    }
  }' > "$dir/shards/ui-mutation-shard-2/stryker-incremental.json"
  for shard in 1 2; do
    echo 0123456789abcdef0123456789abcdef01234567 > "$dir/shards/ui-mutation-shard-$shard/stryker-incremental.commit"
    echo fedcba9876543210fedcba9876543210fedcba98 > "$dir/shards/ui-mutation-shard-$shard/stryker-incremental.setup"
  done
  printf '%s' "$dir"
}

# Rewrites <file> through the jq <filter>.
edit() { jq "$2" "$1" > "$1.tmp" && mv "$1.tmp" "$1"; }

merge() { "$script" "$1/plan.json" "$1/shards" "$1/out" 2>&1; }

expect() {
  local label="$1" dir="$2" want_status="$3" needle="$4" out status
  out=$(merge "$dir"); status=$?
  if [ "$status" -ne "$want_status" ]; then
    fail "$label" "exit $want_status" "exit $status with: $out"
  elif [[ "$out" != *"$needle"* ]]; then
    fail "$label" "output containing '$needle'" "$out"
  else
    pass "$label"
  fi
}

merged_is() {
  local label="$1" dir="$2" filter="$3" want="$4" actual
  actual=$(jq -c "$filter" "$dir/out/stryker-incremental.json" 2>&1 || true)
  if [ "$actual" = "$want" ]; then pass "$label"; else fail "$label" "$want" "$actual"; fi
}

file_is() {
  local label="$1" file="$2" want="$3" actual
  actual=$(cat "$file" 2>/dev/null || echo '<missing>')
  if [ "$actual" = "$want" ]; then pass "$label"; else fail "$label" "$want" "$actual"; fi
}

nothing_out() {
  local label="$1" dir="$2"
  if [ -z "$(ls -A "$dir/out")" ]; then pass "$label"; else fail "$label" 'an empty output' "$(ls "$dir/out")"; fi
}

echo 'ui-mutation-merge.sh'

dir=$(fixture none)
edit "$dir/plan.json" '.shards = [] | .split = []'
rm -r "$dir/shards/ui-mutation-shard-1" "$dir/shards/ui-mutation-shard-2"
expect 'a plan with no shard has nothing to merge' "$dir" 0 'nothing to mutate'
nothing_out 'and writes nothing' "$dir"

dir=$(fixture single)
edit "$dir/plan.json" '.shards = [{shard: 1}] | .split = []'
edit "$dir/shards/ui-mutation-shard-1/stryker-incremental.json" ".config.mutate = $config"
rm -r "$dir/shards/ui-mutation-shard-2"
expect 'one shard passes through' "$dir" 0 ''
if cmp -s "$dir/shards/ui-mutation-shard-1/stryker-incremental.json" "$dir/out/stryker-incremental.json"; then
  pass 'its report unchanged'
else
  fail 'its report unchanged' 'the same bytes' "$(diff "$dir/shards/ui-mutation-shard-1/stryker-incremental.json" "$dir/out/stryker-incremental.json" | head -5)"
fi
file_is 'with its commit' "$dir/out/stryker-incremental.commit" 0123456789abcdef0123456789abcdef01234567
file_is 'and its setup' "$dir/out/stryker-incremental.setup" fedcba9876543210fedcba9876543210fedcba98

dir=$(fixture single-narrowed)
edit "$dir/plan.json" '.shards = [{shard: 1}] | .split = []'
expect 'one shard that was narrowed is refused' "$dir" 1 'shard 1 mutated'
nothing_out 'and writes nothing' "$dir"

dir=$(fixture two)
expect 'two shards merge' "$dir" 0 ''
merged_is 'shard 1 owns the files it was not told to leave' "$dir" \
  '[.files["src/a.ts", "src/c.ts"].mutants[].status]' '["Killed","Killed","NoCoverage"]'
merged_is 'shard 2 owns the listed file' "$dir" '[.files["src/b.ts"].mutants[].status]' '["Killed","Killed","Timeout"]'
merged_is 'no carried result survives' "$dir" '[.files[].mutants[] | select(.statusReason == "carried")] | length' '0'
merged_is 'every file of the scope is there' "$dir" '.files | keys' '["src/a.ts","src/b.ts","src/c.ts"]'
merged_is 'shard 2'\''s tests map to shard 1'\''s ids by file, name and position' "$dir" \
  '[.files["src/b.ts"].mutants[] | {killedBy, coveredBy}]' \
  '[{"killedBy":["2"],"coveredBy":["2","0"]},{"killedBy":["3"],"coveredBy":["3"]},{"killedBy":null,"coveredBy":null}]'
merged_is 'shard 1'\''s test ids stand' "$dir" '[.files["src/a.ts"].mutants[] | {killedBy, coveredBy}]' \
  '[{"killedBy":["0"],"coveredBy":["0","1"]},{"killedBy":["1"],"coveredBy":["1"]}]'
merged_is 'the tests are shard 1'\''s' "$dir" '.testFiles' "$(jq -c '.testFiles' "$dir/shards/ui-mutation-shard-1/stryker-incremental.json")"
merged_is 'mutant ids are unique' "$dir" '[.files[].mutants[].id] | (unique | length) == length and length == 6' 'true'
merged_is 'the rest is shard 1'\''s' "$dir" '{schemaVersion, config}' \
  "$(jq -c '{schemaVersion, config}' "$dir/shards/ui-mutation-shard-1/stryker-incremental.json")"
file_is 'the commit both shards measured' "$dir/out/stryker-incremental.commit" 0123456789abcdef0123456789abcdef01234567
file_is 'and their setup' "$dir/out/stryker-incremental.setup" fedcba9876543210fedcba9876543210fedcba98

dir=$(fixture no-commit)
rm "$dir"/shards/ui-mutation-shard-*/stryker-incremental.commit "$dir"/shards/ui-mutation-shard-*/stryker-incremental.setup
expect 'shards that recorded no commit merge' "$dir" 0 ''
file_is 'and record none' "$dir/out/stryker-incremental.commit" '<missing>'

dir=$(fixture emptied)
edit "$dir/shards/ui-mutation-shard-2/stryker-incremental.json" 'del(.files["src/b.ts"])'
expect 'a listed file with no mutants left in shard 2' "$dir" 0 ''
merged_is 'has no entry, though shard 1 carries it' "$dir" '.files | keys' '["src/a.ts","src/c.ts"]'

dir=$(fixture missing)
rm "$dir/shards/ui-mutation-shard-2/stryker-incremental.json"
expect 'a missing shard report is refused' "$dir" 1 'shard 2 wrote no report'
nothing_out 'and nothing is written' "$dir"

dir=$(fixture wide)
edit "$dir/shards/ui-mutation-shard-2/stryker-incremental.json" '.config.mutate = ["src/b.ts", "src/c.ts"]'
expect 'shard 2 not narrowed to the plan'\''s list is refused' "$dir" 1 'shard 2 mutated'

dir=$(fixture overlap)
edit "$dir/shards/ui-mutation-shard-1/stryker-incremental.json" ".config.mutate = $config"
expect 'shard 1 that also mutated the listed file is refused' "$dir" 1 'shard 1 mutated'

dir=$(fixture commits)
echo 1111111111111111111111111111111111111111 > "$dir/shards/ui-mutation-shard-2/stryker-incremental.commit"
expect 'shards that measured different commits are refused' "$dir" 1 'commit'

dir=$(fixture setups)
rm "$dir/shards/ui-mutation-shard-2/stryker-incremental.setup"
expect 'shards that recorded different setups are refused' "$dir" 1 'setup'

dir=$(fixture schema)
edit "$dir/shards/ui-mutation-shard-2/stryker-incremental.json" '.schemaVersion = "2"'
expect 'shards with different schema versions are refused' "$dir" 1 'schema'

dir=$(fixture stray)
edit "$dir/shards/ui-mutation-shard-2/stryker-incremental.json" '.files["src/d.ts"] = {language: "typescript", source: "d", mutants: []}'
expect 'a file in shard 2'\''s report that no shard owns is refused' "$dir" 1 'src/d.ts'

dir=$(fixture unknown-test)
edit "$dir/shards/ui-mutation-shard-2/stryker-incremental.json" '.files["src/b.ts"].mutants[0].coveredBy += ["7"]'
expect 'a test id shard 2'\''s report does not list is refused' "$dir" 1 'test 7'

dir=$(fixture renamed-test)
edit "$dir/shards/ui-mutation-shard-2/stryker-incremental.json" '.testFiles["src/b.test.ts"].tests[0].name = "b renamed"'
expect 'a shard 2 test shard 1 did not run is refused' "$dir" 1 'b renamed'

dir=$(fixture moved-test)
edit "$dir/shards/ui-mutation-shard-2/stryker-incremental.json" '.testFiles["src/b.test.ts"].tests[0].location.start.line = 4'
expect 'a shard 2 test at another position is refused' "$dir" 1 'b one'

dir=$(fixture ambiguous)
edit "$dir/shards/ui-mutation-shard-1/stryker-incremental.json" '.testFiles["src/b.test.ts"].tests[1].location.start.line = 2'
edit "$dir/shards/ui-mutation-shard-2/stryker-incremental.json" '.testFiles["src/b.test.ts"].tests[1].location.start.line = 2'
expect 'a test two tests share the file, name and position of is refused' "$dir" 1 'b one'

dir=$(fixture ambiguous-unused)
edit "$dir/shards/ui-mutation-shard-1/stryker-incremental.json" \
  '.testFiles["src/a.test.ts"].tests += [{id: "4", name: "a three", location: {start: {line: 11, column: 3}}}, {id: "5", name: "a three", location: {start: {line: 11, column: 3}}}]'
expect 'two alike tests no shard 2 mutant names still merge' "$dir" 0 ''

gate() {
  local label="$1" statuses="$2" want_status="$3" needle="$4" report="$work/gate.json" out status
  jq -n --argjson statuses "$statuses" \
    '{schemaVersion: "1.0", thresholds: {high: 100, low: 100, break: 100},
      files: {"src/a.ts": {mutants: [$statuses[] | {status: .}]}}}' > "$report"
  out=$("$script" --gate "$report" 2>&1); status=$?
  if [ "$status" -eq "$want_status" ] && [[ "$out" == *"$needle"* ]]; then
    pass "$label"
  else
    fail "$label" "exit $want_status with '$needle'" "exit $status with: $out"
  fi
}
gate 'the gate passes a merged report with every mutant detected' '["Killed","Timeout","Ignored"]' 0 '100% (2 of 2 detected)'
gate 'the gate fails a survivor' '["Killed","Survived"]' 1 'below the break threshold, 100%'
gate 'the gate fails a mutant without coverage' '["Killed","NoCoverage"]' 1 'below the break threshold'
gate 'the gate refuses a run left pending' '["Killed","Pending"]' 1 'pending'

if [ "$failures" -gt 0 ]; then
  echo "$failures failure(s)"
  exit 1
fi
echo 'all passed'
