#!/usr/bin/env bash
# Usage: scripts/hands-on.sh [check]
#
# The hands-on wizard: walks the maintainer through the hands-on checks in
# tools/hands-on/checks.json (tools/hands-on/README.md) on one device, against
# the running testbed (scripts/testbed.sh), and writes the run's report to
# testbed/reports/<device>/<started, UTC>.json, its logs and images to the
# folder beside it named for the report.
#
# A run asks for the device; when that device has an unfinished report, it
# resumes it at its next unanswered check, with its scope. Otherwise it has the
# testbed pull the latest build and offers to reload onto it, then asks for the
# scope (blocking, all, or since-last: checks whose latest answer on the device
# was issue or skip, or that no report on it answered) and the OS and browser
# versions.
#
# Each area opens with its summary and the state to start in (Enter start,
# s skip area, q stop); a skipped area records its checks as skips and runs
# nothing. Then it runs the setup and asks each check: a check with a command
# first asks to run it (r), then for the answer (Enter ok, i issue, s skip,
# n note, t timer for a check with a wait, u undo, q stop). An issue or note
# takes dragged-in images, moved into the report's folder; every answer but ok
# saves the testbed's logs from when the check was shown. u takes back this
# area's previous answer and asks again. "Anything else?" (i, n, u, Enter when
# done) ends the area and runs the reset. The reset of an area whose setup ran
# also runs on q, at exit and on Ctrl-C. The report is written after every
# answer and undo.
#
# `check` validates the checks file.
#
# HANDS_ON_CHECKS, HANDS_ON_REPORTS and HANDS_ON_TESTBED override the checks
# file, the reports folder and testbed.sh; HANDS_ON_TICK the timer's tick in
# seconds (default 1).
#
# Exit: 0 done or stopped; 1 an invalid checks file, a failed step or reset;
# 2 usage; 130 Ctrl-C.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
checks="${HANDS_ON_CHECKS:-$root/tools/hands-on/checks.json}"
reports="${HANDS_ON_REPORTS:-$root/testbed/reports}"
testbed="${HANDS_ON_TESTBED:-$root/scripts/testbed.sh}"
tick="${HANDS_ON_TICK:-1}"

die() { printf 'hands-on: %s\n' "$*" >&2; exit 1; }

# The commands a check may run; testbed.sh says how many arguments each takes.
commands=(fast normal expire-session unlock due delete)

validation='
  def commands: $commands;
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
   | missing($area; {id: "string", name: "string", summary: "string", startIn: "string", tapAround: "string", checks: "array"}),
     ((.setup // [], .reset // []) | if type == "array" then .[] | command_error($area) else "\($area): setup and reset are lists of commands" end),
     ((.checks // [])[]
      | ("check \(.id // "?")") as $check
      | missing($check; {id: "string", text: "string", devices: "array", blocking: "boolean", refs: "array"}),
        ((.devices // [])[] | select(. as $device | type != "string" or ($devices | has($device)) == false) | "\($check): unknown device \(.)"),
        (if has("command") then .command | command_error($check) else empty end),
        (if has("wait") and ((.wait | type) != "number" or .wait != (.wait | floor) or .wait <= 0)
         then "\($check): wait is not a positive whole number of seconds" else empty end),
        (if (.id | type) == "string" and (.id | endswith(".anything-else")) then "\($check): ids ending in .anything-else are reserved for anything-else entries" else empty end))),
  ([(.areas // [])[].id] | duplicates("area")),
  ([(.areas // [])[].checks[]?.id] | duplicates("check"))
'

validate() {
  local errors
  jq empty "$checks" 2>/dev/null || die "$checks is not valid JSON"
  local arities
  arities="$("$testbed" arities "${commands[@]}")" || die "cannot read the commands' arguments from $testbed"
  errors="$(jq -r --argjson commands "$arities" "$validation" "$checks")"
  [ -z "$errors" ] || { printf '%s\n' "$errors" | sed 's/^/hands-on: /' >&2; exit 1; }
}

now() { date -u +%Y-%m-%dT%H:%M:%SZ; }

# stop: q, or the end of the input.
stop() {
  if [ -n "$report" ]; then
    printf '\nStopped. Run scripts/hands-on.sh again to resume %s.\n' "$report"
  else
    printf '\nStopped.\n'
  fi
  exit 0
}

# key [enter]: one keystroke into $key; with `enter`, Enter is the empty key.
key() {
  while :; do
    IFS= read -r -s -n1 key || stop
    [ -n "$key" ] || [ "${1:-}" = enter ] && return
  done
}

# allowed <keys>: whether $key is one of the keys, `_` standing for Enter.
allowed() {
  if [ -z "$key" ]; then [[ "$1" == *_* ]]; else [ "$key" != _ ] && [[ "$1" == *"$key"* ]]; fi
}

# choose <prompt> <keys> [wait]: one of the keys into $key, `_` standing for Enter. With a wait,
# t counts it down on the prompt line, one key read per tick, and t again restarts it.
choose() {
  local prompt="$1" keys="$2" wait="${3:-0}" left status
  printf '%s> ' "$prompt"
  while :; do
    key enter
    if [ "$key" = t ] && [ "$wait" -gt 0 ]; then
      left="$wait"
      while [ "$left" -gt 0 ]; do
        printf '\r\033[K%s  %ss left> ' "$prompt" "$left"
        status=0
        IFS= read -r -s -n1 -t "$tick" key || status=$?
        if [ "$status" -gt 128 ]; then
          left=$((left - 1))
        elif [ "$status" -ne 0 ]; then
          stop
        elif [ "$key" = t ]; then
          left="$wait"
        elif allowed "$keys"; then
          printf '%s\n' "$key"
          return
        fi
      done
      printf '\r\033[K\a%s> ' "$prompt"
      continue
    fi
    if allowed "$keys"; then
      printf '%s\n' "$key"
      return
    fi
  done
}

# ask <prompt>: one line into $answer.
ask() {
  printf '%s ' "$1"
  IFS= read -r answer || stop
}

# testbed_run <command as a JSON array> [log]: with `log`, the command and its output also go to the
# check's log.
testbed_run() {
  local args
  mapfile -t args < <(jq -r '.[]' <<<"$1")
  printf '  $ scripts/testbed.sh %s\n' "${args[*]}"
  if [ "${2:-}" = log ]; then
    printf '$ scripts/testbed.sh %s\n' "${args[*]}" >>"$command_log"
    "$testbed" "${args[@]}" 2>&1 | tee -a "$command_log"
  else
    "$testbed" "${args[@]}"
  fi
}

# write <jq filter> [jq args...]: applies the filter to the report, keeps the results in
# report order, and replaces the file whole.
write() {
  local filter="$1"; shift
  jq "$@" "$filter"' | .results |= sort_by(if .answer == "issue" then (if .blocking then 0 else 1 end) else 2 end)' \
    "$report" >"$report.part"
  mv "$report.part" "$report"
}

knobs() {
  "$testbed" status | jq -c .knobs || die "cannot read the testbed's status"
}

# This area's answers in this run, newest last: the result as written, the position it was asked
# at, its log and its images ({from, to}, paths of `to` relative to the report's folder).
undo_results=()
undo_positions=()
undo_logs=()
undo_images=()

forget_answers() {
  undo_results=()
  undo_positions=()
  undo_logs=()
  undo_images=()
}

undoable() { [ "${#undo_results[@]}" -gt 0 ]; }

# undo: takes back the newest answer and sets $position to where it was asked.
undo() {
  local n=$((${#undo_results[@]} - 1)) from to
  write 'del(.results[] | select(. == $r))' --argjson r "${undo_results[$n]}"
  [ -z "${undo_logs[$n]}" ] || rm -f "$report_dir/${undo_logs[$n]}"
  while IFS= read -r -d '' from && IFS= read -r -d '' to; do
    if ! mv -n "$report_dir/$to" "$from" 2>/dev/null || [ -e "$report_dir/$to" ]; then
      printf '  %s stays at %s\n' "$from" "$report_dir/$to"
    fi
  done < <(jq -j '.[] | .from, "\u0000", .to, "\u0000"' <<<"${undo_images[$n]}")
  printf '  took back %s\n' "$(jq -r '"\(.id): \(.answer)"' <<<"${undo_results[$n]}")"
  position="${undo_positions[$n]}"
  unset 'undo_results[n]' 'undo_positions[n]' 'undo_logs[n]' 'undo_images[n]'
}

# taken <path> [paths...]: whether the path is among the others.
taken() {
  local path="$1" other
  shift
  for other in "$@"; do [ "$other" != "$path" ] || return 0; done
  return 1
}

# images: dragged-in paths into $picked, a line at a time until an empty one, split as Terminal
# escapes a drag (read without -r). A line with a path that isn't a file, or that is already
# taken, is refused whole.
images() {
  local words bad line path
  picked=()
  while :; do
    printf 'Images (drag them in, Enter when done)? '
    read -a words || stop
    [ "${#words[@]}" -gt 0 ] || return 0
    bad=()
    line=()
    for path in "${words[@]}"; do
      if [ -f "$path" ] && ! taken "$path" ${picked[@]+"${picked[@]}"} ${line[@]+"${line[@]}"}; then
        line+=("$path")
      else
        bad+=("$path")
      fi
    done
    if [ "${#bad[@]}" -gt 0 ]; then
      printf '  not a file, or given twice; nothing on that line taken: %s\n' "${bad[*]}"
    else
      picked+=("${line[@]}")
    fi
  done
}

# answer <base> <answer fields> <file name> [images...]: records the answer at $position, shown at
# $shown. Every answer but ok gets its log, and the images are moved beside the report.
answer() {
  local base="$1" fields="$2" name="$3"; shift 3
  local at knobs log="" moved='[]' n=0 path file ext to result
  at="$(now)"
  knobs="$(knobs)"
  if [ "$(jq -r .answer <<<"$fields")" != ok ]; then
    mkdir -p "$report_dir/$stem"
    log="$stem/$name.log"
    {
      cat "$command_log"
      printf '$ scripts/testbed.sh logs %s %s\n' "$shown" "$at"
      "$testbed" logs "$shown" "$at" 2>&1 || printf "(the testbed's logs could not be read)\n"
    } >"$report_dir/$log"
    for path in "$@"; do
      n=$((n + 1))
      file="${path##*/}"
      ext=""
      [[ "$file" != *.* ]] || ext=".${file##*.}"
      to="$stem/$name-$n$ext"
      mv "$path" "$report_dir/$to"
      moved="$(jq -c --arg from "$path" --arg to "$to" '. + [{from: $from, to: $to}]' <<<"$moved")"
    done
  fi
  result="$(jq -nc --argjson base "$base" --argjson fields "$fields" --arg shown "$shown" --arg log "$log" \
    --argjson moved "$moved" --argjson knobs "$knobs" --arg at "$at" \
    '$base + $fields + {shownAt: $shown}
     + (if $log == "" then {} else {log: $log} end)
     + (if ($moved | length) > 0 then {images: [$moved[].to]} else {} end)
     + {knobs: $knobs, answeredAt: $at}')"
  write '.results += [$r]' --argjson r "$result"
  undo_results+=("$result")
  undo_positions+=("$position")
  undo_logs+=("$log")
  undo_images+=("$moved")
}

# issue_or_note <i or n> <base> <file name>
issue_or_note() {
  local fields
  if [ "$1" = i ]; then
    local seen
    ask 'What did you see?'; seen="$answer"
    ask 'What did you expect?'
    fields="$(jq -nc --arg s "$seen" --arg e "$answer" '{answer: "issue", seen: $s, expected: $e}')"
  else
    ask 'Note:'
    fields="$(jq -nc --arg n "$answer" '{answer: "note", note: $n}')"
  fi
  images
  answer "$2" "$fields" "$3" ${picked[@]+"${picked[@]}"}
}

skip() {
  ask 'Why (optional)?'
  answer "$1" "$(jq -nc --arg r "$answer" '{answer: "skip"} + (if $r == "" then {} else {reason: $r} end)')" "$2"
}

# ask_check <area name> <check as JSON> <area count> <run position>: sets $outcome to answered or undo.
ask_check() {
  local check="$2" id base command wait undo_key undo_label
  id="$(jq -r .id <<<"$check")"
  base="$(jq -c --arg area "$area_id" '{id, area: $area, text, blocking, refs}' <<<"$check")"
  command="$(jq -c '.command // empty' <<<"$check")"
  wait="$(jq '.wait // 0' <<<"$check")"
  shown="$(now)"
  : >"$command_log"
  jq -r --arg at "$1 $((position + 1))/$3 · run $4/$total" '"\n[\($at)] \(.id)\(if .blocking then "  (blocking)" else "" end)", .text,
    (if (.refs | length) > 0 then "refs: \(.refs | join(" "))" else empty end),
    (if .command then "r runs: scripts/testbed.sh \(.command | join(" "))" else empty end)' <<<"$check"
  outcome=answered
  undo_key=""; undo_label=""
  if undoable; then undo_key=u; undo_label="  u undo"; fi
  if [ -n "$command" ]; then
    while :; do
      choose "r run  s skip$undo_label  q stop" "rsq$undo_key"
      case "$key" in
        r) testbed_run "$command" log && break || echo "  the command failed; r to try again" ;;
        s) skip "$base" "$id"; return ;;
        u) outcome=undo; return ;;
        q) stop ;;
      esac
    done
  fi
  local timer_key="" timer_label=""
  if [ "$wait" -gt 0 ]; then timer_key=t; timer_label="  t timer"; fi
  choose "Enter ok  i issue  s skip  n note$timer_label$undo_label  q stop" "_isnq$timer_key$undo_key" "$wait"
  case "$key" in
    "") answer "$base" '{"answer":"ok"}' "$id" ;;
    i | n) issue_or_note "$key" "$base" "$id" ;;
    s) skip "$base" "$id" ;;
    u) outcome=undo ;;
    q) stop ;;
  esac
}

# anything_else: one prompt; sets $outcome to answered, undo or done.
anything_else() {
  local base k undo_key="" undo_label=""
  base="$(jq -nc --arg area "$area_id" '{id: "\($area).anything-else", area: $area, text: "Anything else?", blocking: false, refs: []}')"
  if undoable; then undo_key=u; undo_label="  u undo"; fi
  shown="$(now)"
  : >"$command_log"
  choose "Anything else? i issue  n note$undo_label  Enter done  q stop" "_inq$undo_key"
  outcome=answered
  case "$key" in
    "") outcome='done' ;;
    i | n)
      k="$(jq --arg id "$area_id.anything-else" '[.results[] | select(.id == $id)] | length + 1' "$report")"
      issue_or_note "$key" "$base" "$area_id.anything-else-$k" ;;
    u) outcome=undo ;;
    q) stop ;;
  esac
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
  rm -f "$command_log"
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

# latest_build <status>: has the testbed pull the latest build, offers to reload onto it when it
# differs from the running one, and says how far edge is behind origin/master.
latest_build() {
  local status="$1" pulled changed revision behind
  echo 'Pulling the latest build:'
  if ! pulled="$("$testbed" pull)" || ! jq -e 'type == "object"' <<<"$pulled" >/dev/null 2>&1; then
    echo "The latest build couldn't be checked; going on with the running one."
    return 0
  fi
  changed="$(jq -r --argjson s "$status" 'to_entries[] | select(.value != null)
    | select(.value.revision != $s.build[.key].revision)
    | "  \(.key): \($s.build[.key].revision // "none") running, \(.value.revision // "none") pulled"' <<<"$pulled")"
  if [ -n "$changed" ]; then
    printf 'A newer build arrived:\n%s\n' "$changed"
    choose 'Enter reload  s keep current' '_s'
    [ -n "$key" ] || testbed_run '["reload"]' || die "the reload failed"
  fi
  revision="$(jq -r '.worker.revision // empty' <<<"$pulled")"
  [ -n "$revision" ] || return 0
  git -C "$root" fetch --quiet origin master 2>/dev/null || return 0
  behind="$(git -C "$root" rev-list --count "$revision..origin/master" 2>/dev/null)" || return 0
  case "$behind" in
    0) ;;
    1) echo 'edge is 1 commit behind origin/master; CI may still be publishing.' ;;
    *) printf 'edge is %s commits behind origin/master; CI may still be publishing.\n' "$behind" ;;
  esac
}

start() {
  local file status started
  report=""
  for file in "$reports/$device"/*.json; do
    [ -e "$file" ] && [ "$(jq -r .finished "$file")" = null ] && report="$file"
  done
  if [ -n "$report" ]; then
    scope="$(jq -r .scope "$report")"
    last_area="$(jq -r --slurpfile c "$checks" '[.results[] | select(.reason != "area skipped") | .area] as $answered
      | [$c[0].areas[].id | select(. as $a | $answered | index($a))] | last // ""' "$report")"
    printf 'Resuming %s (%s).\n' "$report" "$scope"
    status="$("$testbed" status)" || die "cannot read the testbed's status: run scripts/testbed.sh first"
    [ "$(jq -c .build <<<"$status")" = "$(jq -c .build "$report")" ] \
      || printf 'The testbed runs another build than the report records: %s\n' "$(jq -c .build <<<"$status")"
    return
  fi
  status="$("$testbed" status)" || die "cannot read the testbed's status: run scripts/testbed.sh first"
  latest_build "$status"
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

# skip_area <checks as JSON lines>: records each check as skipped with the area, in one write.
skip_area() {
  local knobs
  knobs="$(knobs)"
  write '.results += [$todo[] | {id, area: $area, text, blocking, refs, answer: "skip", reason: "area skipped", knobs: $knobs, answeredAt: $at}]' \
    --argjson todo "$(jq -sc . <<<"$1")" --arg area "$area_id" --argjson knobs "$knobs" --arg at "$(now)"
}

# run_area <area index>: an area with nothing left to ask is skipped, unless a stopped run's last answer
# was in it: then only its "anything else?" is asked.
run_area() {
  local i="$1" name count command tapped=""
  local todo=()
  mapfile -t todo < <(askable "$i")
  count="${#todo[@]}"
  area_id="$(jq -r --argjson i "$i" '.areas[$i].id' "$checks")"
  name="$(jq -r --argjson i "$i" '.areas[$i].name' "$checks")"
  forget_answers
  if [ "$count" -eq 0 ]; then
    [ "$area_id" = "$last_area" ] || return 0
    printf '\n== %s ==\n' "$name"
    jq -r --argjson i "$i" '"Tap around: \(.areas[$i].tapAround)"' "$checks"
    position=0
    while :; do
      anything_else
      case "$outcome" in done) break ;; undo) undo ;; esac
    done
    forget_answers
    return
  fi
  area_number=$((area_number + 1))
  jq -r --argjson i "$i" --arg n "$area_number of $areas_to_ask" \
    '.areas[$i] | "\n== \(.name) (area \($n)) ==", .summary, "Start in: \(.startIn)"' "$checks"
  choose 'Enter start  s skip area  q stop' '_sq'
  case "$key" in
    s) skip_area "$(printf '%s\n' "${todo[@]}")"; asked=$((asked + count)); return ;;
    q) stop ;;
  esac
  pending_reset="$i"
  while IFS= read -r command; do
    testbed_run "$command" || die "the setup $command failed"
  done < <(jq -c --argjson i "$i" '.areas[$i].setup // [] | .[]' "$checks")
  position=0
  while :; do
    if [ "$position" -lt "$count" ]; then
      tapped=""
      ask_check "$name" "${todo[$position]}" "$count" "$((asked + position + 1))"
      case "$outcome" in answered) position=$((position + 1)) ;; undo) undo ;; esac
    else
      [ -n "$tapped" ] || jq -r --argjson i "$i" '"\nTap around: \(.areas[$i].tapAround)"' "$checks"
      tapped=1
      anything_else
      case "$outcome" in done) break ;; undo) undo ;; esac
    fi
  done
  reset
  forget_answers
  asked=$((asked + count))
}

run() {
  validate
  [[ "$tick" =~ ^[0-9]*\.?[0-9]+$ ]] && awk -v t="$tick" 'BEGIN { exit !(t > 0) }' \
    || die "HANDS_ON_TICK is not a number of seconds above 0: $tick"
  command_log="$(mktemp)"
  trap on_exit EXIT
  trap 'exit 130' INT
  trap 'exit 143' TERM
  report=""
  last_area=""
  pick_device
  start
  report_dir="$(dirname "$report")"
  stem="$(basename "$report" .json)"
  previous="$(latest)"
  local i areas n
  areas="$(jq '.areas | length' "$checks")"
  total=0
  areas_to_ask=0
  for ((i = 0; i < areas; i++)); do
    n="$(askable "$i" | wc -l | tr -d ' ')"
    total=$((total + n))
    [ "$n" -eq 0 ] || areas_to_ask=$((areas_to_ask + 1))
  done
  asked=0
  area_number=0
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
