#!/usr/bin/env bash
# Usage: scripts/ui-mutation-merge.sh <plan> <shard-1> <shard-2> <out>
#
# Merges the shards a pull request's UI mutation run was split into
# (ui-mutation-changed.sh --plan and --shard) into one incremental file:
# <out>/stryker-incremental.json, with the .commit and .setup the shards
# recorded. <shard-1> and <shard-2> hold each shard's stryker-incremental.*.
#   - The plan lists no shard: nothing to mutate, exit 0, nothing written.
#   - One shard: its files, unchanged.
#   - Two: shard 2 owns the plan's `split` files, shard 1 every other file in
#     its report. Each report also carries the baseline's results for the
#     other shard's files, untested; those are dropped. A listed file missing
#     from shard 2's report has no mutants left, so it has no entry. Mutant ids
#     are renumbered; shard 2's killedBy and coveredBy are mapped onto shard
#     1's tests by test file, name and position.
# Refused, exit 1 and nothing written: a shard with no report; a shard whose
# report's config.mutate is not what the plan gave it; shards that disagree on
# the commit, the setup or the schema version; a file in shard 2's report that
# neither shard owns; a test of shard 2 that is not exactly one test of each
# report. Exit 2: bad arguments.
#
# See docs/mutation-testing.md, "The UI".
set -euo pipefail

[ "$#" -eq 4 ] || { sed -n '2,21p' "$0" | sed 's/^# \{0,1\}//' >&2; exit 2; }
plan="$1" one="$2" two="$3" out="$4"
name=stryker-incremental

refuse() { echo "merge refused: $1" >&2; exit 1; }

[ -f "$plan" ] || refuse "no plan at $plan"
shards=$(jq -r '.shards | length' "$plan")
mutate=$(jq -c '.mutate' "$plan")

if [ "$shards" -eq 0 ]; then
  echo 'the plan lists no shard; nothing to mutate'
  exit 0
fi

for shard in $(seq "$shards"); do
  dir=$one
  [ "$shard" -eq 1 ] || dir=$two
  [ -f "$dir/$name.json" ] || refuse "shard $shard wrote no report"
done

# Compares one recorded file of the two shards; absent in both is agreement.
agree() {
  if [ -f "$one/$name.$1" ] || [ -f "$two/$name.$1" ]; then
    cmp -s "$one/$name.$1" "$two/$name.$1" 2>/dev/null || refuse "the shards recorded different ${2}s"
  fi
}

mkdir -p "$out"

if [ "$shards" -eq 1 ]; then
  jq -e --argjson mutate "$mutate" '.config.mutate == $mutate' "$one/$name.json" >/dev/null \
    || refuse "shard 1 mutated $(jq -c '.config.mutate' "$one/$name.json"), the plan gives it $mutate"
  cp "$one/$name".* "$out/"
  exit 0
fi

agree commit commit
agree setup setup

readonly MERGE='
  def refuse($message): "merge refused: \($message)\n" | halt_error(1);
  def tests: [.testFiles // {} | to_entries[] | .key as $file | .value.tests // [] | .[]
    | {id, key: [$file, .name, .location.start.line, .location.start.column]}];
  $plan.split as $split
  | if .[0].schemaVersion != .[1].schemaVersion then
      refuse("the shards wrote schema versions \(.[0].schemaVersion) and \(.[1].schemaVersion)")
    elif .[0].config.mutate != ($plan.mutate + ($split | map("!" + .))) then
      refuse("shard 1 mutated \(.[0].config.mutate | tojson), the plan gives it \($plan.mutate + ($split | map("!" + .)) | tojson)")
    elif .[1].config.mutate != $split then
      refuse("shard 2 mutated \(.[1].config.mutate | tojson), the plan gives it \($split | tojson)")
    else . end
  | .[0] as $one | .[1] as $two
  | ($one.files | with_entries(select(.key | IN($split[]) | not))) as $owned
  | ([$two.files | keys[] | select((IN($split[]) or in($owned)) | not)]) as $stray
  | if ($stray | length) > 0 then refuse("\($stray | join(", ")) is in shard 2'"'"'s report, but neither shard owns it") else . end
  | ($one | tests | group_by(.key) | map({key: (.[0].key | tojson), value: (if length == 1 then .[0].id else null end)})
     | from_entries) as $ids
  | ($two | tests | group_by(.key) | map(length as $n | .[] | {key: .id, value: {key, single: ($n == 1)}}) | from_entries) as $keys
  | def remap: map(
      . as $id | ($keys[$id] // refuse("shard 2 names test \($id), which its report does not list")) as $test
      | if $test.single | not then refuse("shard 2 runs more than one test \($test.key | tojson)") else . end
      | ($ids[$test.key | tojson] // refuse("shard 2'"'"'s test \($test.key | tojson) is not exactly one test of shard 1")));
    ($two.files | with_entries(select(.key | IN($split[])))
     | map_values(.mutants |= map(
         (if .killedBy then .killedBy |= remap else . end)
         | (if .coveredBy then .coveredBy |= remap else . end)))) as $listed
  | ($owned + $listed) as $files
  | $one
  | .files = (reduce ($files | keys_unsorted[]) as $path ({next: 0, files: {}};
      .next as $next
      | .files[$path] = ($files[$path] | .mutants |= (to_entries | map(.value.id = (.key + $next | tostring) | .value)))
      | .next += ($files[$path].mutants | length)) | .files)
'

jq -e --slurpfile plan "$plan" -s '$plan[0] as $plan | '"$MERGE" "$one/$name.json" "$two/$name.json" >"$out/$name.json.tmp" \
  || { rm -f "$out/$name.json.tmp"; exit 1; }
mv "$out/$name.json.tmp" "$out/$name.json"
for kind in commit setup; do
  [ ! -f "$one/$name.$kind" ] || cp "$one/$name.$kind" "$out/"
done
