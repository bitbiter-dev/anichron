#!/usr/bin/env bash
# Usage: scripts/hands-on.sh [check]
#
# The hands-on wizard: walks the maintainer through the hands-on checks in
# tools/hands-on/checks.json (tools/hands-on/README.md) on one device, against
# the running testbed (scripts/testbed.sh), and writes the run's report to
# testbed/reports/<device>/<started, UTC>.json.
#
# A run asks for the device; when that device has an unfinished report, it
# resumes it at its next unanswered check, with its scope. Otherwise it asks
# for the scope (blocking, all, or since-last: checks whose latest answer on
# the device was issue or skip, or that no report on it answered) and the OS
# and browser versions. Per area it runs the setup, asks each check (o ok,
# i issue, s skip, n note, r run the check's command, q stop), asks "anything
# else?" (i, n, Enter when done) and runs the reset. The reset of an area whose
# setup ran also runs on q, at exit and on Ctrl-C. The report is written after
# every answer.
#
# `check` validates the checks file.
#
# HANDS_ON_CHECKS, HANDS_ON_REPORTS and HANDS_ON_TESTBED override the checks
# file, the reports folder and testbed.sh.
#
# Exit: 0 done or stopped; 1 an invalid checks file, a failed step or reset;
# 2 usage; 130 Ctrl-C.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
checks="${HANDS_ON_CHECKS:-$root/tools/hands-on/checks.json}"
reports="${HANDS_ON_REPORTS:-$root/testbed/reports}"
testbed="${HANDS_ON_TESTBED:-$root/scripts/testbed.sh}"

die() { printf 'hands-on: %s\n' "$*" >&2; exit 1; }

# The commands a check may run, with their number of arguments.
validation='
  def commands: {"fast": 0, "normal": 0, "expire-session": 1, "unlock": 1, "due": 1, "delete": 0};
  def command_error($where):
    if type == "array" and length > 0 and all(.[]; type == "string")
       and (.[0] as $name | commands[$name] == length - 1)
    then empty
    else "\($where): \(tojson) is not a command a check may run (\(commands | keys_unsorted | join(", ")))"
    end;
  def missing($where; $fields):
    . as $o | $fields | to_entries[]
    | select(.key as $key | ($o | has($key)) == false or ($o[$key] | type) != .value)
    | "\($where): \(.key) is missing or not a \(.value)";
  def duplicates($kind): group_by(.)[] | select(length > 1) | "duplicate \($kind) id \(.[0])";
  (if (.devices | type) == "object" and (.devices | length) > 0 then empty else "devices: an object of device id to name" end),
  (if (.areas | type) == "array" then empty else "areas: a list" end),
  ((.devices // {}) as $devices
   | (.areas // [])[]
   | ("area \(.id // "?")") as $area
   | missing($area; {id: "string", name: "string", preconditions: "array", tapAround: "string", checks: "array"}),
     ((.setup // [], .reset // []) | if type == "array" then .[] | command_error($area) else "\($area): setup and reset are lists of commands" end),
     ((.checks // [])[]
      | ("check \(.id // "?")") as $check
      | missing($check; {id: "string", text: "string", devices: "array", blocking: "boolean", refs: "array"}),
        ((.devices // [])[] | select(. as $device | type != "string" or ($devices | has($device)) == false) | "\($check): unknown device \(.)"),
        (if has("command") then .command | command_error($check) else empty end),
        (if (.id | type) == "string" and (.id | endswith(".anything-else")) then "\($check): ids ending in .anything-else are reserved for anything-else entries" else empty end))),
  ([(.areas // [])[].id] | duplicates("area")),
  ([(.areas // [])[].checks[]?.id] | duplicates("check"))
'

validate() {
  local errors
  jq empty "$checks" 2>/dev/null || die "$checks is not valid JSON"
  errors="$(jq -r "$validation" "$checks")"
  [ -z "$errors" ] || { printf '%s\n' "$errors" | sed 's/^/hands-on: /' >&2; exit 1; }
}

now() { date -u +%Y-%m-%dT%H:%M:%SZ; }

# stop: q, or the end of the input.
stop() {
  printf '\nStopped. Run scripts/hands-on.sh again to resume %s.\n' "$report"
  exit 0
}

# key [enter]: one keystroke into $key; with `enter`, Enter is the empty key.
key() {
  while :; do
    IFS= read -r -s -n1 key || stop
    [ -n "$key" ] || [ "${1:-}" = enter ] && return
  done
}

# ask <prompt>: one line into $answer.
ask() {
  printf '%s ' "$1"
  IFS= read -r answer || stop
}

# testbed_run <command as a JSON array>
testbed_run() {
  local args
  mapfile -t args < <(jq -r '.[]' <<<"$1")
  printf '  $ scripts/testbed.sh %s\n' "${args[*]}"
  "$testbed" "${args[@]}"
}

# write <jq filter> [jq args...]: applies the filter to the report, keeps the results in
# report order, and replaces the file whole.
write() {
  local filter="$1"; shift
  jq "$@" "$filter"' | .results |= sort_by(if .answer == "issue" then (if .blocking then 0 else 1 end) else 2 end)' \
    "$report" >"$report.part"
  mv "$report.part" "$report"
}

# record <result as JSON>: adds the result with the knobs active now.
record() {
  local knobs
  knobs="$("$testbed" status | jq -c .knobs)" || die "cannot read the testbed's status"
  write '.results += [$result + {knobs: $knobs, answeredAt: $at}]' \
    --argjson result "$1" --argjson knobs "$knobs" --arg at "$(now)"
}

# answer_check <area id> <check as JSON>: one of ok, issue, skip or note; r runs the command first.
answer_check() {
  local check="$2" base command
  base="$(jq -c --arg area "$1" '{id, area: $area, text, blocking, refs}' <<<"$check")"
  command="$(jq -c '.command // empty' <<<"$check")"
  while :; do
    printf '%s> ' "${command:+r run  }"
    key
    echo "$key"
    case "$key" in
      o) record "$(jq -c '. + {answer: "ok"}' <<<"$base")"; return ;;
      i) issue "$base"; return ;;
      s)
        ask 'Why (optional)?'
        record "$(jq -c --arg r "$answer" '. + {answer: "skip"} + (if $r == "" then {} else {reason: $r} end)' <<<"$base")"
        return ;;
      n) ask 'Note:'; record "$(jq -c --arg n "$answer" '. + {answer: "note", note: $n}' <<<"$base")"; return ;;
      r) [ -z "$command" ] || testbed_run "$command" || echo "  the command failed; answer when ready" ;;
      q) stop ;;
    esac
  done
}

issue() {
  local seen
  ask 'What did you see?'; seen="$answer"
  ask 'What did you expect?'
  record "$(jq -c --arg s "$seen" --arg e "$answer" '. + {answer: "issue", seen: $s, expected: $e}' <<<"$1")"
}

# anything_else <area id>
anything_else() {
  local base
  base="$(jq -nc --arg area "$1" '{id: "\($area).anything-else", area: $area, text: "Anything else?", blocking: false, refs: []}')"
  while :; do
    printf 'Anything else? i issue  n note  Enter done  q stop> '
    key enter
    echo "$key"
    case "$key" in
      "") return ;;
      i) issue "$base" ;;
      n) ask 'Note:'; record "$(jq -c --arg n "$answer" '. + {answer: "note", note: $n}' <<<"$base")" ;;
      q) stop ;;
    esac
  done
}

pending_reset=""
reset_failed=""

# reset: the reset of the area whose setup ran, once.
reset() {
  [ -n "$pending_reset" ] || return 0
  local area="$pending_reset" command
  pending_reset=""
  while IFS= read -r command; do
    testbed_run "$command" || { printf 'hands-on: the reset %s failed\n' "$command" >&2; reset_failed=1; }
  done < <(jq -c --argjson i "$area" '.areas[$i].reset // [] | .[]' "$checks")
}

on_exit() {
  local status=$?
  trap - EXIT
  reset
  [ -z "$reset_failed" ] || [ "$status" -ne 0 ] || status=1
  exit "$status"
}

pick_device() {
  local ids
  mapfile -t ids < <(jq -r '.devices | keys_unsorted[]' "$checks")
  jq -r '.devices | to_entries | to_entries[] | "  \(.key + 1) \(.value.value)"' "$checks"
  while :; do
    ask 'Device?'
    [[ "$answer" =~ ^[0-9]+$ ]] && [ "$answer" -ge 1 ] && [ "$answer" -le "${#ids[@]}" ] && break
  done
  device="${ids[$((answer - 1))]}"
}

pick_scope() {
  local scopes=(blocking all since-last)
  printf '  1 blocking checks only\n  2 all checks\n  3 since the last report: issues, skips and new checks\n'
  while :; do
    ask 'Scope?'
    [[ "$answer" =~ ^[1-3]$ ]] && break
  done
  scope="${scopes[$((answer - 1))]}"
}

# latest: each check id's latest answer across the device's finished reports.
latest() {
  local finished=()
  local file
  for file in "$reports/$device"/*.json; do
    [ -e "$file" ] && [ "$file" != "$report" ] && finished+=("$file")
  done
  if [ "${#finished[@]}" -eq 0 ]; then
    echo '{}'
    return
  fi
  jq -s 'map(select(.finished != null) | .results[]) | reduce .[] as $r ({}; .[$r.id] = $r.answer)' "${finished[@]}"
}

# askable <area index>: the area's checks to ask, one JSON object per line.
askable() {
  jq -c --argjson i "$1" --arg device "$device" --arg scope "$scope" --argjson latest "$previous" \
    --argjson answered "$(jq -c '[.results[].id]' "$report")" \
    '.areas[$i].checks[]
     | select(has("notCovered") | not)
     | select(.devices | index($device))
     | select(.id as $id | $answered | index($id) | not)
     | select(if $scope == "blocking" then .blocking
              elif $scope == "since-last" then ($latest[.id] // "issue") as $a | $a == "issue" or $a == "skip"
              else true end)' "$checks"
}

start() {
  local file status started
  report=""
  for file in "$reports/$device"/*.json; do
    [ -e "$file" ] && [ "$(jq -r .finished "$file")" = null ] && report="$file"
  done
  if [ -n "$report" ]; then
    scope="$(jq -r .scope "$report")"
    last_area="$(jq -r --slurpfile c "$checks" '[.results[].area] as $answered
      | [$c[0].areas[].id | select(. as $a | $answered | index($a))] | last // ""' "$report")"
    printf 'Resuming %s (%s).\n' "$report" "$scope"
    status="$("$testbed" status)" || die "cannot read the testbed's status: run scripts/testbed.sh first"
    [ "$(jq -c .build <<<"$status")" = "$(jq -c .build "$report")" ] \
      || printf 'The testbed runs another build than the report records: %s\n' "$(jq -c .build <<<"$status")"
    return
  fi
  pick_scope
  ask 'OS and version?'; local os="$answer"
  ask 'Browser and version (or the app)?'; local browser="$answer"
  status="$("$testbed" status)" || die "cannot read the testbed's status: run scripts/testbed.sh first"
  started="$(now)"
  mkdir -p "$reports/$device"
  report="$reports/$device/$(tr -d ':-' <<<"$started").json"
  jq -n --arg device "$device" --arg name "$(jq -r --arg d "$device" '.devices[$d]' "$checks")" \
    --arg scope "$scope" --arg os "$os" --arg browser "$browser" --argjson build "$(jq -c .build <<<"$status")" \
    --arg started "$started" \
    '{device: $device, deviceName: $name, scope: $scope, os: $os, browser: $browser, build: $build,
      started: $started, finished: null, results: []}' >"$report.part"
  mv "$report.part" "$report"
}

# run_area <area index>: an area with nothing left to ask is skipped, unless a stopped run's last answer
# was in it: then only its "anything else?" is asked.
run_area() {
  local i="$1" check command n=0 id
  local todo=()
  mapfile -t todo < <(askable "$i")
  id="$(jq -r --argjson i "$i" '.areas[$i].id' "$checks")"
  if [ "${#todo[@]}" -eq 0 ]; then
    [ "$id" = "$last_area" ] || return 0
    jq -r --argjson i "$i" '.areas[$i] | "\n== \(.name) =="' "$checks"
    anything_else "$id"
    return
  fi
  jq -r --argjson i "$i" '.areas[$i] | "\n== \(.name) ==", (.preconditions[] | "  - \(.)"), "Tap around: \(.tapAround)"' "$checks"
  pending_reset="$i"
  while IFS= read -r command; do
    testbed_run "$command" || die "the setup $command failed"
  done < <(jq -c --argjson i "$i" '.areas[$i].setup // [] | .[]' "$checks")
  for check in "${todo[@]}"; do
    n=$((n + 1))
    jq -r --arg n "$n/${#todo[@]}" '"\n[\($n)] \(.id)\(if .blocking then "  (blocking)" else "" end)", .text,
      (if (.refs | length) > 0 then "refs: \(.refs | join(" "))" else empty end),
      (if .command then "r runs: scripts/testbed.sh \(.command | join(" "))" else empty end),
      "o ok  i issue  s skip  n note  q stop"' <<<"$check"
    answer_check "$id" "$check"
  done
  anything_else "$id"
  reset
}

run() {
  validate
  trap on_exit EXIT
  trap 'exit 130' INT
  trap 'exit 143' TERM
  report=""
  last_area=""
  pick_device
  start
  previous="$(latest)"
  local i areas
  areas="$(jq '.areas | length' "$checks")"
  for ((i = 0; i < areas; i++)); do
    run_area "$i"
  done
  write '.finished = $at' --arg at "$(now)"
  printf '\nReport: %s\n' "$report"
}

case "${1:-}" in
  "") run ;;
  check) [ $# -eq 1 ] || exit 2; validate ;;
  *) echo 'usage: scripts/hands-on.sh [check]' >&2; exit 2 ;;
esac
