#!/usr/bin/env bash
# Tests for hands-on.sh. Run: scripts/hands-on.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
script="$here/hands-on.sh"
failures=0
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }

# check <label> <expected> <actual>
check() {
  if [ "$2" = "$3" ]; then pass "$1"; else fail "$1" "$2" "$3"; fi
}

cat > "$work/checks.json" <<'JSON'
{
  "devices": { "phone": "Phone", "laptop": "Laptop" },
  "areas": [
    {
      "id": "session",
      "name": "Session",
      "preconditions": ["Signed out"],
      "tapAround": "Sign in and out.",
      "setup": [["fast"]],
      "reset": [["normal"], ["unlock", "mira"]],
      "checks": [
        { "id": "session.a", "text": "Check A", "devices": ["phone", "laptop"], "blocking": true, "refs": ["#1"], "command": ["expire-session", "mira"] },
        { "id": "session.b", "text": "Check B", "devices": ["phone"], "blocking": false, "refs": [] },
        { "id": "session.c", "text": "Check C", "devices": ["laptop"], "blocking": true, "refs": [] },
        { "id": "session.d", "text": "Check D", "devices": ["phone"], "blocking": true, "refs": [], "notCovered": "takes hours" }
      ]
    },
    {
      "id": "home",
      "name": "Home",
      "preconditions": [],
      "tapAround": "Scroll.",
      "checks": [
        { "id": "home.a", "text": "Home A", "devices": ["phone", "laptop"], "blocking": false, "refs": ["#2", "#3"] },
        { "id": "home.b", "text": "Home B", "devices": ["phone"], "blocking": true, "refs": [] }
      ]
    }
  ]
}
JSON

# variant <name> <jq filter>: writes $work/<name>.json, the fixture changed by the filter.
variant() {
  jq "$2" "$work/checks.json" > "$work/$1.json"
}

# assert_check <label> <expected status> <expected message fragment> <checks file>
assert_check() {
  local out status
  out=$(HANDS_ON_CHECKS="$4" "$script" check 2>&1); status=$?
  if [ "$status" -ne "$2" ]; then
    fail "$1" "exit $2" "exit $status with: $out"
  elif [[ "$out" != *"$3"* ]]; then
    fail "$1" "$3" "$out"
  else
    pass "$1"
  fi
}

echo "check"

assert_check 'a valid file passes' 0 '' "$work/checks.json"
variant duplicate '.areas[1].checks[0].id = "session.a"'
assert_check 'a duplicate check id fails' 1 'duplicate check id session.a' "$work/duplicate.json"
variant duplicate-area '.areas[1].id = "session"'
assert_check 'a duplicate area id fails' 1 'duplicate area id session' "$work/duplicate-area.json"
variant missing 'del(.areas[0].checks[1].blocking)'
assert_check 'a check missing a field fails' 1 'check session.b: blocking' "$work/missing.json"
variant missing-area 'del(.areas[1].tapAround)'
assert_check 'an area missing a field fails' 1 'area home: tapAround' "$work/missing-area.json"
variant unknown '.areas[1].checks[1].devices = ["phone", "tablet"]'
assert_check 'an unknown device fails' 1 'check home.b: unknown device tablet' "$work/unknown.json"
variant command '.areas[0].checks[0].command = ["reset"]'
assert_check 'a command outside the allowlist fails, naming the allowed ones' 1 'check session.a: ["reset"] is not a command a check may run (fast, normal, expire-session, unlock, due, delete)' "$work/command.json"
variant arity '.areas[0].reset[1] = ["unlock"]'
assert_check 'a command with the wrong number of arguments fails' 1 'area session: ["unlock"]' "$work/arity.json"
variant reserved '.areas[1].checks[0].id = "home.anything-else"'
assert_check 'a check id ending in .anything-else fails' 1 'check home.anything-else: ' "$work/reserved.json"
echo '{' > "$work/broken.json"
assert_check 'a file that is not JSON fails' 1 'not valid JSON' "$work/broken.json"
assert_check 'the real checks file passes' 0 '' "$here/../tools/hands-on/checks.json"

# A fake testbed.sh: logs each call to $work/testbed.log; `fast` and `normal` flip the knobs
# `status` prints. $work/fail-<command> makes that command fail; with $work/sync present,
# `fast` writes a line to it first.
mkdir -p "$work/bin"
cat > "$work/bin/testbed.sh" <<FAKE
#!/usr/bin/env bash
echo "\$*" >> "$work/testbed.log"
[ -f "$work/fail-\$1" ] && { echo "\$1 failed" >&2; exit 1; }
case "\$1" in
  fast) [ -p "$work/sync" ] && echo fast > "$work/sync"; touch "$work/fast" ;;
  normal) rm -f "$work/fast" ;;
  status)
    knobs='{}'; [ -f "$work/fast" ] && knobs='{"JWT__ACCESSTOKENMINUTES":"1"}'
    echo "{\"build\":{\"api\":{\"image\":\"api:edge\",\"revision\":\"abc\"},\"worker\":null},\"knobs\":\$knobs}" ;;
esac
FAKE
chmod +x "$work/bin/testbed.sh"

# wizard <reports folder> <checks file> <stdin>: runs a run; sets out and status.
wizard() {
  rm -f "$work/testbed.log"
  out=$(printf '%s' "$3" | HANDS_ON_REPORTS="$1" HANDS_ON_CHECKS="$2" HANDS_ON_TESTBED="$work/bin/testbed.sh" "$script" 2>&1); status=$?
}

# report <folder>: the one report in the folder.
report() {
  local files=("$1"/*.json)
  [ "${#files[@]}" -eq 1 ] && cat "${files[0]}"
}

# calls: the testbed calls but status, joined by commas.
calls() {
  grep -v '^status$' "$work/testbed.log" | paste -sd, -
}

echo "a run on the phone, every check"

# Session: A (r, then an issue), B (skip, no reason); anything else: a note, then Enter.
# Home: A (a non-blocking issue), B (note); anything else: Enter.
wizard "$work/all" "$work/checks.json" $'1\n2\niOS 26.1\nSafari 26.1\nriseen A\nexpected A\ns\nna remark\n\niseen H\nexpected H\nnfine\n\n'
check 'the run succeeds' 0 "$status"
check 'the setup, the command and the reset run in order, and an area without them runs none' \
  'fast,expire-session mira,normal,unlock mira' "$(calls)"
doc=$(report "$work/all/phone")
check 'the header records the device, scope, versions and build' \
  '{"device":"phone","deviceName":"Phone","scope":"all","os":"iOS 26.1","browser":"Safari 26.1","build":{"api":{"image":"api:edge","revision":"abc"},"worker":null}}' \
  "$(jq -c '{device, deviceName, scope, os, browser, build}' <<<"$doc")"
jq -e '(.started | test("^\\d{4}-\\d\\d-\\d\\dT\\d\\d:\\d\\d:\\d\\dZ$")) and (.finished | test("Z$"))' <<<"$doc" >/dev/null \
  && pass 'the run records its start and finish' || fail 'the run records its start and finish' 'UTC timestamps' "$(jq -c '{started, finished}' <<<"$doc")"
name=$(basename "$(ls "$work/all/phone"/*.json)")
[[ "$name" =~ ^[0-9]{8}T[0-9]{6}Z\.json$ ]] && pass 'the report is named for its start' || fail 'the report is named for its start' 'YYYYMMDDTHHMMSSZ.json' "$name"
check 'blocking issues come first, then other issues, then the rest in file order; the device filter and notCovered leave checks out' \
  'session.a issue,home.a issue,session.b skip,session.anything-else note,home.b note' \
  "$(jq -r '[.results[] | "\(.id) \(.answer)"] | join(",")' <<<"$doc")"
check 'an issue records what was seen and expected, and its check' \
  '{"id":"session.a","area":"session","text":"Check A","blocking":true,"refs":["#1"],"answer":"issue","seen":"seen A","expected":"expected A"}' \
  "$(jq -c '.results[0] | del(.knobs, .answeredAt)' <<<"$doc")"
check 'a skip without a reason records none' \
  '{"id":"session.b","area":"session","text":"Check B","blocking":false,"refs":[],"answer":"skip"}' \
  "$(jq -c '.results[2] | del(.knobs, .answeredAt)' <<<"$doc")"
check 'anything else records a note under the area' \
  '{"id":"session.anything-else","area":"session","text":"Anything else?","blocking":false,"refs":[],"answer":"note","note":"a remark"}' \
  "$(jq -c '.results[3] | del(.knobs, .answeredAt)' <<<"$doc")"
check 'each result records the knobs active when it was answered' \
  'session.a {"JWT__ACCESSTOKENMINUTES":"1"},home.a {},session.b {"JWT__ACCESSTOKENMINUTES":"1"},session.anything-else {"JWT__ACCESSTOKENMINUTES":"1"},home.b {}' \
  "$(jq -r '[.results[] | "\(.id) \(.knobs | tojson)"] | join(",")' <<<"$doc")"
jq -e 'all(.results[]; .answeredAt | test("^\\d{4}-.*Z$"))' <<<"$doc" >/dev/null \
  && pass 'each result records when it was answered' || fail 'each result records when it was answered' 'answeredAt' "$doc"

echo "a blocking run on the laptop"

wizard "$work/blocking" "$work/checks.json" $'2\n1\nmacOS 26\nFirefox 140\noo\n'
check 'the run succeeds' 0 "$status"
doc=$(report "$work/blocking/laptop")
check 'only blocking checks for the laptop are asked, and an area with none is skipped whole' \
  'session.a,session.c' "$(jq -r '[.results[].id] | join(",")' <<<"$doc")"
check 'the scope is recorded' 'blocking' "$(jq -r .scope <<<"$doc")"

echo "since the last report"

mkdir -p "$work/since/phone"
jq -n '{device: "phone", finished: "2026-01-01T00:10:00Z", results: [
  {id: "session.a", answer: "issue"}, {id: "session.b", answer: "skip"}, {id: "home.a", answer: "ok"}]}' \
  > "$work/since/phone/20260101T000000Z.json"
jq -n '{device: "phone", finished: "2026-01-02T00:10:00Z", results: [
  {id: "session.a", answer: "ok"}, {id: "home.a", answer: "issue"}, {id: "home.anything-else", answer: "note"}]}' \
  > "$work/since/phone/20260102T000000Z.json"
before=$(ls "$work/since/phone")
wizard "$work/since" "$work/checks.json" $'1\n3\niOS\nSafari\no\noo\n'
check 'the run succeeds' 0 "$status"
doc=$(jq -s 'map(select(.scope == "since-last"))[0]' "$work/since/phone"/*.json)
check 'checks whose latest answer was an issue or a skip, and new ones, are asked' \
  'session.b,home.a,home.b' "$(jq -r '[.results[].id] | join(",")' <<<"$doc")"

echo "stopping and resuming"

wizard "$work/resume" "$work/checks.json" $'1\n2\niOS\nSafari\noq'
check 'q stops the run without an error' 0 "$status"
[[ "$out" == *'expire-session, unlock, due'* ]] || true
check 'q runs the reset of the area whose setup ran' 'fast,normal,unlock mira' "$(calls)"
doc=$(report "$work/resume/phone")
check 'the stopped run is saved unfinished' 'null 1' "$(jq -r '"\(.finished) \(.results | length)"' <<<"$doc")"
wizard "$work/resume" "$work/checks.json" $'1\nsno time\n\noo\n'
check 'the resumed run succeeds' 0 "$status"
check 'the resumed run reruns the area'"'"'s setup' 'fast,normal,unlock mira' "$(calls)"
doc=$(report "$work/resume/phone")
check 'the resumed run continues the same report at the next unanswered check, with its scope' \
  'all iOS session.a ok,session.b skip,home.a ok,home.b ok' \
  "$(jq -r '"\(.scope) \(.os) " + ([.results[] | "\(.id) \(.answer)"] | join(","))' <<<"$doc")"
check 'a skip records its reason' 'no time' "$(jq -r '.results[1].reason' <<<"$doc")"
jq -e '.finished != null' <<<"$doc" >/dev/null && pass 'the resumed run finishes' || fail 'the resumed run finishes' 'finished set' "$doc"

wizard "$work/else" "$work/checks.json" $'1\n2\niOS\nSafari\nooq'
wizard "$work/else" "$work/checks.json" $'1\nnlater\n\noo\n'
check 'a run stopped at an area'"'"'s "anything else?" asks it again on resume, without the setup' \
  'session.a ok,session.b ok,session.anything-else note,home.a ok,home.b ok' \
  "$(report "$work/else/phone" | jq -r '[.results[] | "\(.id) \(.answer)"] | join(",")')"
check 'and with no reset to run' '' "$(calls)"

wizard "$work/eof" "$work/checks.json" $'1\n2\niOS\nSafari\no'
check 'input ending mid-run stops it' 0 "$status"
check 'and runs the reset' 'fast,normal,unlock mira' "$(calls)"

echo "resets that fail"

touch "$work/fail-normal"
wizard "$work/failing" "$work/checks.json" $'1\n2\niOS\nSafari\noo\noo\n'
check 'a failed reset turns the exit status non-zero' 1 "$status"
[[ "$out" == *'normal failed'* ]] && pass 'and is printed' || fail 'and is printed' 'normal failed' "$out"
check 'the rest of the reset still runs' 'fast,normal,unlock mira' "$(calls)"
rm "$work/fail-normal"

echo "Ctrl-C"

mkfifo "$work/sync" "$work/keys"
exec 3<> "$work/keys" 4<> "$work/sync"
rm -f "$work/testbed.log"
set -m
HANDS_ON_REPORTS="$work/interrupt" HANDS_ON_CHECKS="$work/checks.json" HANDS_ON_TESTBED="$work/bin/testbed.sh" \
  "$script" < "$work/keys" > "$work/interrupt.out" 2>&1 3>&- 4>&- &
pid=$!
set +m
printf '1\n2\niOS\nSafari\n' >&3
if read -r -t 30 -u 4 _; then
  kill -INT "$pid"
  exec 3>&-
  wait "$pid"; status=$?
  check 'Ctrl-C ends the run with 130' 130 "$status"
  check 'Ctrl-C runs the reset of the area whose setup ran' 'fast,normal,unlock mira' "$(calls)"
else
  kill "$pid"
  exec 3>&-
  fail 'Ctrl-C' 'the setup to run' "$(cat "$work/interrupt.out")"
fi

echo
if [ "$failures" -eq 0 ]; then
  echo 'all hands-on tests passed'
else
  echo "$failures hands-on test(s) failed"
  exit 1
fi
