#!/usr/bin/env bash
# Post-processing for Stryker JSON reports. See docs/mutation-testing.md.
# Needs bash and jq; no CI context required.
set -euo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

usage() {
  cat >&2 <<'EOF'
usage:
  mutation-report.sh badge <report.json>            shields.io endpoint payload
  mutation-report.sh compare <a.json> <b.json>      non-zero if detected counts over shared valid mutants differ
  mutation-report.sh gate <report.json>             prints the score; non-zero below the report's break threshold
  mutation-report.sh merge <report.json>...         one report from per-project reports
  mutation-report.sh merge-parts <projects-json> <parts-dir> <out-dir>
      the plan's projects (mutation-changed.sh --matrix), each report where
      download-artifact puts the artifact mutation-part-<name>:
      <parts-dir>/mutation-part-<name>/mutation-report.json, or, when the
      plan has one project, <parts-dir>/mutation-report.json; merged into
      <out-dir>/mutation-report.json beside the viewer, mutation-report.html;
      a project without a report or a refused merge writes nothing
  mutation-report.sh tally <report.json>            {detected, total, score} as JSON
EOF
  exit 2
}

# Shared tally. Every subcommand goes through this, so the "measured nothing"
# guard cannot be omitted on one path.
#
# Ignored and CompileError mutants are excluded, matching Stryker's own
# arithmetic; timeouts count as detected. A detected count of 0 is a valid
# measurement of a bad suite. A detectable total of 0 is a broken run.
readonly TALLY='
  [.files[].mutants[].status] as $s
  | (($s | map(select(. == "Pending")) | length)) as $pending
  | (($s | map(select(. == "Killed" or . == "Timeout")) | length)) as $detected
  | (($s | map(select(. == "Survived" or . == "NoCoverage")) | length)) as $undetected
  | ($detected + $undetected) as $total
  | if $pending > 0 then
      "\($path) has \($pending) pending mutant(s) — the run did not finish, so any score would read better than reality\n" | halt_error(1)
    elif $total == 0 then
      "no detectable mutants in \($path) — refusing to report a number\n" | halt_error(1)
    else
      { detected: $detected, total: $total }
    end
'

tally_of() {
  [ -f "$1" ] || { printf 'report not found: %s\n' "$1" >&2; exit 1; }
  jq -e --arg path "$1" "$TALLY" "$1"
}

# Counts and score in one object, straight from TALLY: the one place that turns
# a tally into a percentage.
#
# No thresholds are read: this reports a measurement, not a verdict, so a report
# without them is still tallyable where `badge` would refuse.
cmd_tally() {
  [ $# -eq 1 ] || usage
  tally_of "$1" | jq -e '
    . + { score: (.detected * 10000 / .total | round / 100) }
  '
}

cmd_gate() {
  [ $# -eq 1 ] || usage
  local tally floor
  tally=$(cmd_tally "$1") || exit 1
  floor=$(jq -e --arg path "$1" '
    if (.thresholds.break | type) != "number" then
      "\($path) has no usable thresholds.break\n" | halt_error(1)
    else .thresholds.break end
  ' "$1")
  jq -r '"Mutation score: \(.score)% (\(.detected) of \(.total) detected)"' <<<"$tally"
  jq -e --argjson floor "$floor" '.detected * 100 >= $floor * .total' <<<"$tally" >/dev/null \
    || { printf 'below the break threshold, %s%%\n' "$floor" >&2; return 1; }
}

cmd_badge() {
  [ $# -eq 1 ] || usage
  local tally thresholds
  tally=$(cmd_tally "$1")
  # Bands come from the report's own thresholds, which Stryker copies from
  # stryker-config.json — so the badge cannot drift from the configured gate.
  # Both keys are required: jq treats `x >= null` as true, so a partial
  # thresholds object would silently green the badge.
  thresholds=$(jq -e --arg path "$1" '
    if (.thresholds.high | type) != "number" or (.thresholds.low | type) != "number" then
      "\($path) has no usable thresholds.high/.low — cannot choose a badge colour\n" | halt_error(1)
    else .thresholds end
  ' "$1")
  jq -n --argjson tally "$tally" --argjson t "$thresholds" '
    $tally.score as $score
    | {
        schemaVersion: 1,
        label: "mutation",
        message: (($score | tostring) + "%"),
        color: (if $score >= $t.high then "brightgreen"
                elif $score >= $t.low then "yellow"
                else "red" end)
      }
  '
}

# Guards the upstream defect that under-reports kills at concurrency above 1.
# It keeps killed-plus-survived constant while moving the split, so any single
# run looks self-consistent — comparing detected counts is what discriminates.
# Detected counts over the mutants valid in both runs. A mutant that is a
# RuntimeError or CompileError in only one run (a looping mutant can crash the
# host under load and time out alone) is left out and named, not counted.
readonly COMPARE='
  def valid: . == "Killed" or . == "Timeout" or . == "Survived" or . == "NoCoverage";
  def detected: . == "Killed" or . == "Timeout";
  def statuses: [.files | to_entries[] | .key as $file | .value.mutants[] | {key: "\($file)#\(.id)", value: .status}] | from_entries;
  ($a[0] | statuses) as $x | ($b[0] | statuses) as $y
  | if ($x | keys) != ($y | keys) then
      "the reports mutate different code; compare needs two runs of one commit\n" | halt_error(1)
    else
      ($x | keys | map(select(($x[.] | valid) and ($y[.] | valid)))) as $shared
      | {
          a: ($shared | map(select($x[.] | detected)) | length),
          b: ($shared | map(select($y[.] | detected)) | length),
          left_out: ($x | keys | map(select(($x[.] | valid) != ($y[.] | valid))) | map("\(.) (\($x[.]) vs \($y[.]))"))
        }
    end
'

cmd_compare() {
  [ $# -eq 2 ] || usage
  tally_of "$1" >/dev/null
  tally_of "$2" >/dev/null
  local result a b
  result=$(jq -n --slurpfile a "$1" --slurpfile b "$2" "$COMPARE")
  jq -r '.left_out[] | "left out, valid in only one run: \(.)"' <<<"$result"
  a=$(jq '.a' <<<"$result")
  b=$(jq '.b' <<<"$result")
  if [ "$a" -eq "$b" ]; then
    printf 'detected counts agree: %s\n' "$a"
    return 0
  fi
  printf 'detected counts diverge: %s (%s) vs %s (%s)\n' "$a" "$1" "$b" "$2" >&2
  printf 'The mutation measurement cannot be trusted; see docs/mutation-testing.md.\n' >&2
  return 1
}

# Per-project reports (one Stryker run per mutation target, ADR 0010) become one
# report of the same schema. Mutant ids are per-run counters, so each is
# prefixed with its report's position. A file in several reports comes from
# the one that tested any of its mutants (Ignored and CompileError ones were not tested). Anything that would make the merged report claim more than
# its parts do is refused instead.
readonly MERGE='
  def refuse($message): "merge refused: \($message)\n" | halt_error(1);
  [.[].schemaVersion] as $versions
  | if ($versions | unique | length) > 1 then refuse("schema versions differ: \($versions | unique | join(", "))")
    elif $versions[0] != "2" then refuse("unknown schema version \($versions[0]); merge knows version 2")
    elif ([.[].thresholds] | unique | length) > 1 then refuse("thresholds differ between the reports")
    else . end
  | def tested: any(.file.mutants[]; .status != "Ignored" and .status != "CompileError");
    ([to_entries[] | (.key + 1) as $n | .value.files | to_entries[]
      | {path: .key, file: (.value | .mutants |= map(.id = "\($n).\(.id)"))}]
     | group_by(.path)) as $groups
  | ([$groups[] | select(map(select(tested)) | length > 1) | .[0].path]) as $shared
  | if ($shared | length) > 0 then refuse("\($shared | join(", ")) is tested in more than one report") else . end
  | ([.[].testFiles // {} | .[].tests // [] | .[] | {id, name}] | unique | group_by(.id)
     | map(select(length > 1)[0].id)) as $renamed
  | if ($renamed | length) > 0 then refuse("test id \($renamed | join(", ")) has more than one name") else . end
  | {
      schemaVersion: .[0].schemaVersion,
      thresholds: .[0].thresholds,
      projectRoot: (
        [.[].projectRoot | split("/")] as $roots
        | first(range($roots | map(length) | min; -1; -1) | select(. as $n | $roots | map(.[0:$n]) | unique | length == 1))
        | $roots[0][0:.] | join("/")
      ),
      files: ($groups | map({key: .[0].path, value: ((map(select(tested)) + .)[0].file)}) | from_entries),
      testFiles: (
        [.[].testFiles // {} | to_entries[]] | group_by(.key)
        | map({ key: .[0].key, value: (.[0].value + { tests: ([.[].value.tests // [] | .[]] | unique_by(.id)) }) })
        | from_entries
      )
    }
'

cmd_merge() {
  [ $# -ge 1 ] || usage
  local report
  for report in "$@"; do
    [ -f "$report" ] || { printf 'report not found: %s\n' "$report" >&2; exit 1; }
  done
  jq -e -s "$MERGE" "$@"
}

cmd_merge_parts() {
  [ $# -eq 3 ] || usage
  local projects="$1" parts="$2" out="$3" name report missing=() reports=()
  jq -e 'type == "array" and length > 0' >/dev/null 2>&1 <<<"$projects" \
    || { echo '::error::No mutation target list to merge against'; exit 1; }
  while IFS= read -r name; do
    report="$parts/mutation-part-$name/mutation-report.json"
    if [ "$(jq length <<<"$projects")" -eq 1 ]; then
      report="$parts/mutation-report.json"
    fi
    if [ -f "$report" ]; then
      reports+=("$report")
    else
      missing+=("$name")
    fi
  done < <(jq -r '.[].name' <<<"$projects")
  if [ "${#missing[@]}" -gt 0 ]; then
    echo "::error::No mutation report from: ${missing[*]}"
    exit 1
  fi
  mkdir -p "$out"
  cmd_merge "${reports[@]}" > "$out/mutation-report.json.tmp" \
    || { rm -f "$out/mutation-report.json.tmp"; exit 1; }
  mv "$out/mutation-report.json.tmp" "$out/mutation-report.json"
  cp "$here/mutation-viewer.html" "$out/mutation-report.html"
}

case "${1:-}" in
  badge) shift; cmd_badge "$@" ;;
  compare) shift; cmd_compare "$@" ;;
  gate) shift; cmd_gate "$@" ;;
  merge) shift; cmd_merge "$@" ;;
  merge-parts) shift; cmd_merge_parts "$@" ;;
  tally) shift; cmd_tally "$@" ;;
  *) usage ;;
esac
