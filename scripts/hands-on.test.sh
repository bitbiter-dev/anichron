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

# has <label> <fragment> <text>: the text holds the fragment.
has() {
  if [[ "$3" == *"$2"* ]]; then pass "$1"; else fail "$1" "$2" "$3"; fi
}

# lacks <label> <fragment> <text>: the text doesn't hold the fragment.
lacks() {
  if [[ "$3" != *"$2"* ]]; then pass "$1"; else fail "$1" "no $2" "$3"; fi
}

cat > "$work/checks.json" <<'JSON'
{
  "devices": { "phone": "Phone", "laptop": "Laptop" },
  "areas": [
    {
      "id": "session",
      "name": "Session",
      "summary": "Signing in and out.",
      "startIn": "Signed out",
      "tapAround": "Sign in and out.",
      "setup": [["fast"]],
      "reset": [["normal"], ["unlock"]],
      "checks": [
        { "id": "session.a", "text": "Check A", "devices": ["phone", "laptop"], "blocking": true, "refs": ["#1"], "command": ["expire-session", "mira"] },
        { "id": "session.b", "text": "Check B", "devices": ["phone"], "blocking": false, "refs": [], "wait": 3 },
        { "id": "session.c", "text": "Check C", "devices": ["laptop"], "blocking": true, "refs": [] },
        { "id": "session.d", "text": "Check D", "devices": ["phone"], "blocking": true, "refs": [], "notCovered": "takes hours" }
      ]
    },
    {
      "id": "home",
      "name": "Home",
      "summary": "Home's cards.",
      "startIn": "Signed in, on Home",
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
variant missing-summary 'del(.areas[1].summary)'
assert_check 'an area without a summary fails' 1 'area home: summary is missing or not a string' "$work/missing-summary.json"
variant list-start '.areas[0].startIn = ["Signed out"]'
assert_check 'an area whose startIn is not a string fails' 1 'area session: startIn is missing or not a string' "$work/list-start.json"
for wait in 0 -5 1.5 '"60"'; do
  variant wait ".areas[0].checks[1].wait = $wait"
  assert_check "a wait of $wait fails" 1 'check session.b: wait is not a positive whole number of seconds' "$work/wait.json"
done
variant unknown '.areas[1].checks[1].devices = ["phone", "tablet"]'
assert_check 'an unknown device fails' 1 'check home.b: unknown device tablet' "$work/unknown.json"
variant command '.areas[0].checks[0].command = ["reset"]'
assert_check 'a command outside the allowlist fails, naming the allowed ones' 1 'check session.a: ["reset"] is not a command a check may run (fast, normal, expire-session, unlock, due, delete)' "$work/command.json"
variant logs '.areas[0].checks[0].command = ["logs", "a", "b"]'
assert_check 'logs is not a command a check may run' 1 'check session.a: ["logs","a","b"] is not a command' "$work/logs.json"
variant arity '.areas[0].reset[1] = ["unlock", "mira"]'
assert_check 'a command with the wrong number of arguments fails' 1 'area session: ["unlock","mira"]' "$work/arity.json"
variant reserved '.areas[1].checks[0].id = "home.anything-else"'
assert_check 'a check id ending in .anything-else fails' 1 'check home.anything-else: ' "$work/reserved.json"
echo '{' > "$work/broken.json"
assert_check 'a file that is not JSON fails' 1 'not valid JSON' "$work/broken.json"
assert_check 'the real checks file passes' 0 '' "$here/../tools/hands-on/checks.json"

# A fake testbed.sh: logs each call to $work/testbed.log; `fast` and `normal` flip the knobs
# `status` prints. $work/fail-<command> makes that command fail; with $work/sync present,
# `fast` writes a line to it first. `status` prints the build in $work/build (default: api abc, no
# worker); `pull` prints $work/pulled (default: that build) and `reload` makes it the build. `logs`
# prints its window.
mkdir -p "$work/bin"
cat > "$work/bin/testbed.sh" <<FAKE
#!/usr/bin/env bash
echo "\$*" >> "$work/testbed.log"
[ -f "$work/fail-\$1" ] && { echo "\$1 failed" >&2; exit 1; }
build='{"api":{"image":"api:edge","revision":"abc"},"worker":null}'
[ -f "$work/build" ] && build=\$(cat "$work/build")
case "\$1" in
  fast) [ -p "$work/sync" ] && echo fast > "$work/sync"; touch "$work/fast" ;;
  normal) rm -f "$work/fast" ;;
  expire-session) echo "expired 1 of \$2's sessions" ;;
  status)
    knobs='{}'; [ -f "$work/fast" ] && knobs='{"JWT__ACCESSTOKENMINUTES":"1"}'
    echo "{\"build\":\$build,\"knobs\":\$knobs}" ;;
  pull) if [ -f "$work/pulled" ]; then cat "$work/pulled"; else echo "\$build"; fi ;;
  reload) cp "$work/pulled" "$work/build" ;;
  logs) echo "log \$2 \$3" ;;
  arities) "$here/testbed.sh" "\$@" ;;
esac
FAKE
chmod +x "$work/bin/testbed.sh"

# A fake git on PATH: logs each call to $work/git.log; rev-list prints $work/behind (default 0);
# $work/fail-git makes every call fail.
cat > "$work/bin/git" <<FAKE
#!/usr/bin/env bash
echo "\$*" >> "$work/git.log"
[ -f "$work/fail-git" ] && exit 1
case " \$* " in
  *' rev-list '*) cat "$work/behind" 2>/dev/null || echo 0 ;;
esac
exit 0
FAKE
chmod +x "$work/bin/git"

# wizard <reports folder> <checks file> <stdin>: runs a run; sets out and status.
wizard() {
  rm -f "$work/testbed.log" "$work/git.log"
  out=$(printf '%s' "$3" | PATH="$work/bin:$PATH" HANDS_ON_REPORTS="$1" HANDS_ON_CHECKS="$2" \
    HANDS_ON_TESTBED="$work/bin/testbed.sh" "$script" 2>&1); status=$?
}

# report <folder>: the one report in the folder.
report() {
  local files=("$1"/*.json)
  [ "${#files[@]}" -eq 1 ] && cat "${files[0]}"
}

# answers <report>: each result's id and answer, joined by commas.
answers() {
  jq -r '[.results[] | "\(.id) \(.answer)"] | join(",")' <<<"$1"
}

# calls: the testbed calls but status, pull, logs and arities, joined by commas.
calls() {
  grep -v -e '^status$' -e '^pull$' -e '^logs ' -e '^arities ' "$work/testbed.log" | paste -sd, -
}

# Keystrokes. The device, the scope and the versions of a new run on the phone, all checks:
new_run=$'1\n2\niOS\nSafari\n'
enter=$'\n'

echo "a run on the phone, every check"

# Session: intro; A (r, then an issue); B (skip, no reason); anything else: a note, then Enter.
# Home: intro; A (a non-blocking issue); B (note); anything else: Enter.
wizard "$work/all" "$work/checks.json" $'1\n2\niOS 26.1\nSafari 26.1\n\nriseen A\nexpected A\n\ns\nna remark\n\n\n\niseen H\nexpected H\n\nnfine\n\n\n'
check 'the run succeeds' 0 "$status"
check 'the setup, the command and the reset run in order, and an area without them runs none' \
  'fast,expire-session mira,normal,unlock' "$(calls)"
doc=$(report "$work/all/phone")
check 'the header records the device, scope, versions and build' \
  '{"device":"phone","deviceName":"Phone","scope":"all","os":"iOS 26.1","browser":"Safari 26.1","build":{"api":{"image":"api:edge","revision":"abc"},"worker":null}}' \
  "$(jq -c '{device, deviceName, scope, os, browser, build}' <<<"$doc")"
jq -e '(.started | test("^\\d{4}-\\d\\d-\\d\\dT\\d\\d:\\d\\d:\\d\\dZ$")) and (.finished | test("Z$"))' <<<"$doc" >/dev/null \
  && pass 'the run records its start and finish' || fail 'the run records its start and finish' 'UTC timestamps' "$(jq -c '{started, finished}' <<<"$doc")"
name=$(basename "$(ls "$work/all/phone"/*.json)")
stem=${name%.json}
[[ "$name" =~ ^[0-9]{8}T[0-9]{6}Z\.json$ ]] && pass 'the report is named for its start' || fail 'the report is named for its start' 'YYYYMMDDTHHMMSSZ.json' "$name"
check 'blocking issues come first, then other issues, then the rest in file order; the device filter and notCovered leave checks out' \
  'session.a issue,home.a issue,session.b skip,session.anything-else note,home.b note' "$(answers "$doc")"
check 'an issue records what was seen and expected, its check, and its log beside the report' \
  "{\"id\":\"session.a\",\"area\":\"session\",\"text\":\"Check A\",\"blocking\":true,\"refs\":[\"#1\"],\"answer\":\"issue\",\"seen\":\"seen A\",\"expected\":\"expected A\",\"log\":\"$stem/session.a.log\"}" \
  "$(jq -c '.results[0] | del(.knobs, .answeredAt, .shownAt)' <<<"$doc")"
check 'a skip without a reason records none' \
  "{\"id\":\"session.b\",\"area\":\"session\",\"text\":\"Check B\",\"blocking\":false,\"refs\":[],\"answer\":\"skip\",\"log\":\"$stem/session.b.log\"}" \
  "$(jq -c '.results[2] | del(.knobs, .answeredAt, .shownAt)' <<<"$doc")"
check 'anything else records a numbered note under the area' \
  "{\"id\":\"session.anything-else\",\"area\":\"session\",\"text\":\"Anything else?\",\"blocking\":false,\"refs\":[],\"answer\":\"note\",\"note\":\"a remark\",\"log\":\"$stem/session.anything-else-1.log\"}" \
  "$(jq -c '.results[3] | del(.knobs, .answeredAt, .shownAt)' <<<"$doc")"
check 'each result records the knobs active when it was answered' \
  'session.a {"JWT__ACCESSTOKENMINUTES":"1"},home.a {},session.b {"JWT__ACCESSTOKENMINUTES":"1"},session.anything-else {"JWT__ACCESSTOKENMINUTES":"1"},home.b {}' \
  "$(jq -r '[.results[] | "\(.id) \(.knobs | tojson)"] | join(",")' <<<"$doc")"
jq -e 'all(.results[]; (.answeredAt | test("^\\d{4}-.*Z$")) and (.shownAt | test("^\\d{4}-\\d\\d-\\d\\dT\\d\\d:\\d\\d:\\d\\dZ$")) and .shownAt <= .answeredAt)' <<<"$doc" >/dev/null \
  && pass 'each result records when it was shown and answered' || fail 'each result records when it was shown and answered' 'shownAt <= answeredAt' "$doc"
check 'every log lies in the folder named for the report' \
  "home.a.log home.b.log session.a.log session.anything-else-1.log session.b.log" \
  "$(cd "$work/all/phone/$stem" && ls session.a.log session.anything-else-1.log session.b.log home.a.log home.b.log | paste -sd' ' -)"
log_a=$(cat "$work/all/phone/$stem/session.a.log")
has "a check's log holds the wizard's command and its output" $'$ scripts/testbed.sh expire-session mira\nexpired 1 of mira\'s sessions' "$log_a"
check "and then the testbed's logs from when the check was shown to when it was answered" \
  "log $(jq -r '.results[0] | "\(.shownAt) \(.answeredAt)"' <<<"$doc")" "$(tail -n 1 <<<"$log_a")"
lacks "another check's log holds no command it didn't run" 'expire-session' "$(cat "$work/all/phone/$stem/session.b.log")"
has 'an area opens with its number, summary and start state' $'== Session (area 1 of 2) ==\nSigning in and out.\nStart in: Signed out\nEnter start  s skip area  q stop>' "$out"
has 'the second area is numbered too' '== Home (area 2 of 2) ==' "$out"
has 'each check shows its place in the area and the run' '[Session 1/2 · run 1/4] session.a  (blocking)' "$out"
has 'and the run counts on across areas' '[Home 2/2 · run 4/4] home.b' "$out"
has 'a check with a command first offers only to run it' $'r runs: scripts/testbed.sh expire-session mira\nr run  s skip  q stop> r' "$out"
has 'then, once it ran, the answers without r' $'expired 1 of mira\'s sessions\nEnter ok  i issue  s skip  n note  q stop> i' "$out"
has 'a check with a wait offers the timer' 'Enter ok  i issue  s skip  n note  t timer  u undo  q stop>' "$out"
has 'the tap-around prompt comes with "Anything else?", after the checks' $'Tap around: Sign in and out.\nAnything else? i issue  n note  u undo  Enter done  q stop>' "$out"

echo "a blocking run on the laptop"

wizard "$work/blocking" "$work/checks.json" $'2\n1\nmacOS 26\nFirefox 140\n\nr\n\n\n'
check 'the run succeeds' 0 "$status"
doc=$(report "$work/blocking/laptop")
check 'only blocking checks for the laptop are asked, and Enter answers ok' \
  'session.a ok,session.c ok' "$(answers "$doc")"
check 'an ok records when it was shown, and no log' 'true' "$(jq 'all(.results[]; has("shownAt") and (has("log") | not))' <<<"$doc")"
has 'an area with none is skipped whole' '[Session 2/2 · run 2/2] session.c' "$out"
lacks 'and gets no intro' '== Home' "$out"
check 'the scope is recorded' 'blocking' "$(jq -r .scope <<<"$doc")"
wizard "$work/blocking-o" "$work/checks.json" $'2\n1\nmacOS 26\nFirefox 140\n\nroq'
check 'o no longer answers ok' '' "$(report "$work/blocking-o/laptop" | answers "$(cat)")"

echo "since the last report"

mkdir -p "$work/since/phone"
jq -n '{device: "phone", finished: "2026-01-01T00:10:00Z", results: [
  {id: "session.a", answer: "issue"}, {id: "session.b", answer: "skip"}, {id: "home.a", answer: "ok"}]}' \
  > "$work/since/phone/20260101T000000Z.json"
jq -n '{device: "phone", finished: "2026-01-02T00:10:00Z", results: [
  {id: "session.a", answer: "ok"}, {id: "home.a", answer: "issue"}, {id: "home.anything-else", answer: "note"}]}' \
  > "$work/since/phone/20260102T000000Z.json"
wizard "$work/since" "$work/checks.json" $'1\n3\niOS\nSafari\n\n\n\n\n\n\n\n'
check 'the run succeeds' 0 "$status"
doc=$(jq -s 'map(select(.scope == "since-last"))[0]' "$work/since/phone"/*.json)
check 'checks whose latest answer was an issue or a skip, and new ones, are asked' \
  'session.b,home.a,home.b' "$(jq -r '[.results[].id] | join(",")' <<<"$doc")"
has 'the progress counts only what the scope asks' '[Home 2/2 · run 3/3] home.b' "$out"

echo "the latest build"

check 'a run with the same build pulls it' 'status,pull,status' "$(grep -e '^status$' -e '^pull$' "$work/testbed.log" | head -3 | paste -sd, -)"
lacks 'and offers no reload' 'Enter reload' "$out"
check 'and, with no revision to compare, asks git nothing' '' "$(cat "$work/git.log" 2>/dev/null)"

echo '{"api":{"image":"api:edge","revision":"new"},"worker":null}' > "$work/pulled"
wizard "$work/newer" "$work/checks.json" $'1\n\n2\niOS\nSafari\nq'
has 'a newer build is offered, with both revisions, before the scope' \
  $'A newer build arrived:\n  api: abc running, new pulled\nEnter reload  s keep current> \n  $ scripts/testbed.sh reload\n  1 blocking checks only' "$out"
check 'Enter reloads' 'reload' "$(calls)"
check 'and the report records the reloaded build' 'new' "$(report "$work/newer/phone" | jq -r .build.api.revision)"
rm -f "$work/build"
wizard "$work/keep" "$work/checks.json" $'1\ns2\niOS\nSafari\nq'
check 's keeps the running build' '' "$(calls)"
check 'and the report records it' 'abc' "$(report "$work/keep/phone" | jq -r .build.api.revision)"
touch "$work/fail-reload"
wizard "$work/reload-fails" "$work/checks.json" $'1\n\n'
check 'a failed reload stops the run' 1 "$status"
rm "$work/fail-reload"

echo '{"api":null,"worker":null}' > "$work/pulled"
wizard "$work/pr-build" "$work/checks.json" $'1\n2\niOS\nSafari\nq'
lacks 'an API the pull left out (another image than edge) is not compared' 'Enter reload' "$out"

touch "$work/fail-pull"
wizard "$work/offline" "$work/checks.json" $'1\n2\niOS\nSafari\nq'
has 'a failed pull is said, and the run goes on' "The latest build couldn't be checked; going on with the running one." "$out"
check 'to the scope' 'all' "$(report "$work/offline/phone" | jq -r .scope)"
rm "$work/fail-pull"
echo 'not json' > "$work/pulled"
wizard "$work/garbled" "$work/checks.json" $'1\n2\niOS\nSafari\nq'
has 'an unreadable pull is a failed one' "couldn't be checked" "$out"

echo '{"api":null,"worker":{"image":"worker:edge","revision":"w1"}}' > "$work/build"
echo '{"api":null,"worker":{"image":"worker:edge","revision":"w1"}}' > "$work/pulled"
echo 2 > "$work/behind"
wizard "$work/behind-run" "$work/checks.json" $'1\n2\niOS\nSafari\nq'
has 'edge behind origin/master is said' 'edge is 2 commits behind origin/master; CI may still be publishing.' "$out"
check 'after fetching master, counting from the pulled Worker revision' \
  "-C $(cd "$here/.." && pwd) fetch --quiet origin master,-C $(cd "$here/.." && pwd) rev-list --count w1..origin/master" \
  "$(paste -sd, - < "$work/git.log")"
echo 0 > "$work/behind"
wizard "$work/level" "$work/checks.json" $'1\n2\niOS\nSafari\nq'
lacks 'edge level with origin/master says nothing' 'behind origin/master' "$out"
echo 2 > "$work/behind"; touch "$work/fail-git"
wizard "$work/no-git" "$work/checks.json" $'1\n2\niOS\nSafari\nq'
lacks 'a git failure says nothing' 'behind origin/master' "$out"
check 'and the run goes on' 0 "$status"
rm -f "$work/fail-git" "$work/behind" "$work/build" "$work/pulled"

echo "areas"

wizard "$work/skip-area" "$work/checks.json" "$new_run"$'s\n\n\n\n'
check 'a run with a skipped area succeeds' 0 "$status"
doc=$(report "$work/skip-area/phone")
check 's at the intro records each askable check as an area skip' \
  '{"id":"session.a","area":"session","text":"Check A","blocking":true,"refs":["#1"],"answer":"skip","reason":"area skipped"},{"id":"session.b","area":"session","text":"Check B","blocking":false,"refs":[],"answer":"skip","reason":"area skipped"}' \
  "$(jq -c '.results[] | select(.area == "session") | del(.knobs, .answeredAt)' <<<"$doc" | paste -sd, -)"
check 'with the knobs and when, but no shownAt or log' 'true' \
  "$(jq '[.results[] | select(.area == "session")] | all(has("knobs") and has("answeredAt") and (has("shownAt") | not) and (has("log") | not))' <<<"$doc")"
check 'and runs neither the setup nor the reset' '' "$(calls)"
lacks 'nor "Anything else?"' 'Tap around: Sign in and out.' "$out"
has 'the run counts on past the skipped area' '[Home 1/2 · run 3/4] home.a' "$out"

wizard "$work/intro-q" "$work/checks.json" "$new_run"q
check 'q at the intro stops' 0 "$status"
check 'with nothing to reset' '' "$(calls)"

wizard "$work/skip-resume" "$work/checks.json" "$new_run"sq
wizard "$work/skip-resume" "$work/checks.json" $'1\n\n\n\n\n'
lacks 'a run stopped after an area skip resumes without asking that area again' '== Session' "$out"
check 'and finishes' 'session.a skip,session.b skip,home.a ok,home.b ok' "$(report "$work/skip-resume/phone" | answers "$(cat)")"

echo "the timer"

wizard "$work/timer" "$work/checks.json" "$new_run"$'\nr\nt\n\nq'
doc=$(report "$work/timer/phone")
check 'a key during the countdown answers' 'session.a ok,session.b ok' "$(answers "$doc")"
has 'the countdown shows on the prompt line' $'\r\033[KEnter ok  i issue  s skip  n note  t timer  u undo  q stop  3s left> ' "$out"
wizard "$work/timer-t" "$work/checks.json" "$new_run"$'\nr\nttq'
has 't during the countdown restarts it' $'3s left> \r\033[KEnter ok  i issue  s skip  n note  t timer  u undo  q stop  3s left> ' "$out"
wizard "$work/timer-u" "$work/checks.json" "$new_run"$'\nr\ntur\n\n\nq'
check 'u during the countdown cancels it and takes back the previous answer' 'session.a ok,session.b ok' "$(report "$work/timer-u/phone" | answers "$(cat)")"
check 'which is asked again from its first step' 'fast,expire-session mira,expire-session mira,normal,unlock' "$(calls)"
wizard "$work/timer-eof" "$work/checks.json" "$new_run"$'\nr\nt'
check 'input ending during the countdown stops the run' 0 "$status"
has 'as a stop' 'Stopped. Run scripts/hands-on.sh again' "$out"
out=$(HANDS_ON_TICK=0 HANDS_ON_CHECKS="$work/checks.json" "$script" </dev/null 2>&1); status=$?
check 'a tick of 0 is refused' 1 "$status"
has 'and named' 'HANDS_ON_TICK is not a number of seconds above 0: 0' "$out"

# The countdown running out: keys through a FIFO, the wizard's output read up to the bell.
mkfifo "$work/timer-keys" "$work/timer-screen"
exec 6<> "$work/timer-keys"
rm -f "$work/testbed.log"
PATH="$work/bin:$PATH" HANDS_ON_TICK=0.01 HANDS_ON_REPORTS="$work/countdown" HANDS_ON_CHECKS="$work/checks.json" \
  HANDS_ON_TESTBED="$work/bin/testbed.sh" "$script" < "$work/timer-keys" > "$work/timer-screen" 2>&1 6>&- &
pid=$!
exec 7< "$work/timer-screen"
printf '%s' "$new_run"$'\nr\nt' >&6
if IFS= read -r -d $'\a' -t 30 -u 7 before; then
  printf '\nq' >&6
  rest=$(cat <&7)
  wait "$pid"; status=$?
  has 'the countdown counts down to its end' '1s left> ' "$before"
  has 'then the bell rings and the prompt returns without it' $'\aEnter ok  i issue  s skip  n note  t timer  u undo  q stop> ' $'\a'"$rest"
  check 'and the answer keys work as before' 'session.a ok,session.b ok' "$(report "$work/countdown/phone" | answers "$(cat)")"
else
  kill "$pid"
  fail 'the countdown running out' 'a bell' "$(cat <&7)"
fi
exec 6>&- 7<&-

echo "images"

mkdir -p "$work/drop/with space" "$work/drop2"
touch "$work/drop/with space/shot one.PNG" "$work/drop/b.HEIC" "$work/drop/noext" "$work/drop/note.png"
drop="$work/drop"
e=${drop// /\\ }
wizard "$work/images" "$work/checks.json" "$new_run"$'\nriseen\nexpected\n'"$e/with\\ space/shot\\ one.PNG $e/b.HEIC"$'\n'"$e/missing.png $e/noext"$'\n'"$e/noext"$'\n\nnmine\n'"$e/note.png"$'\n\nq'
doc=$(report "$work/images/phone")
stem=$(basename "$(ls "$work/images/phone"/*.json)" .json)
check 'an issue lists its images relative to the report, numbered, each with its own extension' \
  "[\"$stem/session.a-1.PNG\",\"$stem/session.a-2.HEIC\",\"$stem/session.a-3\"]" \
  "$(jq -c '.results[] | select(.id == "session.a") | .images' <<<"$doc")"
check 'a note lists its images too' "[\"$stem/session.b-1.png\"]" "$(jq -c '.results[] | select(.id == "session.b") | .images' <<<"$doc")"
check 'the images are moved beside the report' 'session.a-1.PNG session.a-2.HEIC session.a-3 session.b-1.png' \
  "$(cd "$work/images/phone/$stem" && ls session.a-1.PNG session.a-2.HEIC session.a-3 session.b-1.png | paste -sd' ' -)"
check 'and are gone from where they lay' '' "$(find "$work/drop" -type f)"
has 'a line with a path that is not a file is refused, naming it' "nothing on that line taken: $drop/missing.png" "$out"

touch "$work/drop/twice.png"
wizard "$work/images-twice" "$work/checks.json" "$new_run"$'\nrnx\n'"$e/twice.png $e/twice.png"$'\n'"$e/twice.png"$'\n'"$e/twice.png"$'\n\nq'
check 'a file given twice is refused, on one line or across lines, and taken once' '["session.a-1.png"]' \
  "$(report "$work/images-twice/phone" | jq -c '[.results[0].images[] | split("/")[1]]')"
has 'and named, the copy alone' "or given twice; nothing on that line taken: $drop/twice.png"$'\n' "$out"

touch "$work/drop/kept.png"
wizard "$work/images-q" "$work/checks.json" "$new_run"$'\nrnhalf\n'"${drop// /\\ }/kept.png"$'\n'
check 'input ending at the image prompt records nothing' '' "$(report "$work/images-q/phone" | answers "$(cat)")"
[ -f "$work/drop/kept.png" ] && pass 'and moves no image' || fail 'and moves no image' 'kept.png in place' "$(ls "$work/drop")"

echo "a command that fails"

touch "$work/fail-expire-session"
wizard "$work/command-fails" "$work/checks.json" "$new_run"$'\nrrs\nq'
rm "$work/fail-expire-session"
has 'a failed command says so and offers r again' $'expire-session failed\n  the command failed; r to try again\nr run  s skip  q stop> r' "$out"
check 'until the check is answered another way' 'session.a skip' "$(report "$work/command-fails/phone" | answers "$(cat)")"
has "the failed command's output is in the check's log" 'expire-session failed' \
  "$(cat "$work/command-fails/phone"/*/session.a.log)"

echo "logs"

touch "$work/fail-logs"
wizard "$work/no-logs" "$work/checks.json" "$new_run"$'\nrnseen\n\nq'
doc=$(report "$work/no-logs/phone")
stem=$(basename "$(ls "$work/no-logs/phone"/*.json)" .json)
check 'an answer is recorded when the testbed'"'"'s logs cannot be read' 'session.a note' "$(answers "$doc")"
has 'and its log says so' "(the testbed's logs could not be read)" "$(cat "$work/no-logs/phone/$stem/session.a.log")"
rm "$work/fail-logs"

echo "undo"

touch "$work/drop/typo.png"
wizard "$work/undo" "$work/checks.json" "$new_run"$'\nr\nntypo\n'"${drop// /\\ }/typo.png"$'\n\nnx\n\nuuur\n\n\nq'
check 'a run with undos succeeds' 0 "$status"
doc=$(report "$work/undo/phone")
stem=$(basename "$(ls "$work/undo/phone"/*.json)" .json)
check 'u several times takes back answers, "Anything else?" entries included, and asks again' 'session.a ok,session.b ok' "$(answers "$doc")"
[ -f "$work/drop/typo.png" ] && pass 'undoing an answer moves its images back' || fail 'undoing an answer moves its images back' 'typo.png back' "$(ls "$work/drop")"
check 'and deletes its log, leaving the folder empty' '' "$(ls "$work/undo/phone/$stem")"
check 'a check with a command is asked again from its first step' 'fast,expire-session mira,expire-session mira,normal,unlock' "$(calls)"
has 'u is offered once there is an answer to take back' 'Enter ok  i issue  s skip  n note  t timer  u undo  q stop' "$out"
has 'and at "Anything else?"' 'Anything else? i issue  n note  u undo  Enter done  q stop' "$out"
for what in 'session.anything-else: note' 'session.b: note' 'session.a: ok'; do
  has "an undo says what it took back ($what)" "took back $what" "$out"
done
has 'an undone check is shown again' '[Session 1/2 · run 1/4] session.a' "$(sed -n '/took back session.a/,$p' <<<"$out")"

variant second-command '.areas[0].checks[1].command = ["unlock"]'
wizard "$work/undo-command" "$work/second-command.json" "$new_run"$'\nr\nu'
has 'u is offered at a command check'"'"'s first step too' $'r runs: scripts/testbed.sh unlock\nr run  s skip  u undo  q stop> u\n  took back session.a: ok' "$out"

wizard "$work/undo-start" "$work/checks.json" "$new_run"$'\nur\n\n\n\nu\nq'
check 'u at the area'"'"'s start does nothing' 'session.a ok,session.b ok,home.a ok' "$(report "$work/undo-start/phone" | answers "$(cat)")"
has 'and is not offered there' $'[Session 1/2 · run 1/4] session.a  (blocking)\nCheck A\nrefs: #1\nr runs: scripts/testbed.sh expire-session mira\nr run  s skip  q stop>' "$out"
has 'nor at the next area'"'"'s start, the previous area'"'"'s answers out of reach' $'[Home 1/2 · run 3/4] home.a\nHome A\nrefs: #2 #3\nEnter ok  i issue  s skip  n note  q stop>' "$out"

wizard "$work/undo-resume" "$work/checks.json" "$new_run"$'\nr\nq'
wizard "$work/undo-resume" "$work/checks.json" $'1\n\nu\nq'
check 'u after a resume does nothing' 'session.a ok,session.b ok' "$(report "$work/undo-resume/phone" | answers "$(cat)")"
has 'and is not offered' '[Session 1/1 · run 1/3] session.b' "$out"
lacks 'at the first check after the resume' 'u undo' "$(sed -n '/session.b/,/q stop>/p' <<<"$out")"

# An image whose place is taken by the time of the undo: the output is read through a FIFO up to
# the next check's prompt, which asks once the answer and its image are recorded.
touch "$work/drop/taken.png"
mkfifo "$work/undo-keys" "$work/undo-screen"
exec 8<> "$work/undo-keys"
rm -f "$work/testbed.log"
PATH="$work/bin:$PATH" HANDS_ON_REPORTS="$work/undo-taken" HANDS_ON_CHECKS="$work/checks.json" HANDS_ON_TESTBED="$work/bin/testbed.sh" \
  "$script" < "$work/undo-keys" > "$work/undo-screen" 2>&1 8>&- &
pid=$!
exec 9< "$work/undo-screen"
printf '%s' "$new_run"$'\nrnx\n'"${drop// /\\ }/taken.png"$'\n\n' >&8
seen=""
while [[ "$seen" != *'t timer  u undo  q stop'* ]] && IFS= read -r -d '>' -t 30 -u 9 chunk; do seen+="$chunk>"; done
touch "$work/drop/taken.png"
printf 'uq' >&8
out="$seen$(cat <&9)"
wait "$pid"
exec 8>&- 9<&-
taken=$(ls "$work/undo-taken/phone"/*/session.a-1.png 2>/dev/null)
has 'an image whose place is taken again stays beside the report, and says where' "$work/drop/taken.png stays at $taken" "$out"
[ -n "$taken" ] && pass 'and is kept' || fail 'and is kept' 'session.a-1.png beside the report' "$out"

echo "stopping and resuming"

wizard "$work/resume" "$work/checks.json" "$new_run"$'\nr\nq'
check 'q stops the run without an error' 0 "$status"
check 'q runs the reset of the area whose setup ran' 'fast,expire-session mira,normal,unlock' "$(calls)"
doc=$(report "$work/resume/phone")
check 'the stopped run is saved unfinished' 'null 1' "$(jq -r '"\(.finished) \(.results | length)"' <<<"$doc")"
wizard "$work/resume" "$work/checks.json" $'1\n\nsno time\n\n\n\n\n\n'
check 'the resumed run succeeds' 0 "$status"
check 'the resumed run reruns the area'"'"'s setup' 'fast,normal,unlock' "$(calls)"
has 'a resumed run offers no build' 'Resuming' "$out"
lacks 'and pulls nothing' 'pull' "$(cat "$work/testbed.log")"
has 'its totals count what is left' '[Session 1/1 · run 1/3] session.b' "$out"
doc=$(report "$work/resume/phone")
check 'the resumed run continues the same report at the next unanswered check, with its scope' \
  'all iOS session.a ok,session.b skip,home.a ok,home.b ok' \
  "$(jq -r '"\(.scope) \(.os) " + ([.results[] | "\(.id) \(.answer)"] | join(","))' <<<"$doc")"
check 'a skip records its reason' 'no time' "$(jq -r '.results[1].reason' <<<"$doc")"
jq -e '.finished != null' <<<"$doc" >/dev/null && pass 'the resumed run finishes' || fail 'the resumed run finishes' 'finished set' "$doc"

wizard "$work/else" "$work/checks.json" "$new_run"$'\nr\n\nq'
wizard "$work/else" "$work/checks.json" $'1\nnlater\n\n\n\n\n\n\n'
check 'a run stopped at an area'"'"'s "anything else?" asks it again on resume, without the setup' \
  'session.a ok,session.b ok,session.anything-else note,home.a ok,home.b ok' "$(report "$work/else/phone" | answers "$(cat)")"
check 'and with no reset to run' '' "$(calls)"
lacks 'and no intro' '(area' "$(sed -n '/== Session/,/Anything else/p' <<<"$out")"
has 'but with the tap-around prompt' $'== Session ==\nTap around: Sign in and out.\nAnything else?' "$out"

wizard "$work/eof" "$work/checks.json" "$new_run"$'\nr\n'
check 'input ending mid-run stops it' 0 "$status"
check 'and runs the reset' 'fast,expire-session mira,normal,unlock' "$(calls)"

echo "resets that fail"

touch "$work/fail-normal"
wizard "$work/failing" "$work/checks.json" "$new_run"$'\nr\n\n\n\n\n\n\n'
check 'a failed reset turns the exit status non-zero' 1 "$status"
has 'and is printed' 'normal failed' "$out"
check 'the rest of the reset still runs' 'fast,expire-session mira,normal,unlock' "$(calls)"
rm "$work/fail-normal"

echo "Ctrl-C"

mkfifo "$work/sync" "$work/keys"
exec 3<> "$work/keys" 4<> "$work/sync"
rm -f "$work/testbed.log"
set -m
PATH="$work/bin:$PATH" HANDS_ON_REPORTS="$work/interrupt" HANDS_ON_CHECKS="$work/checks.json" HANDS_ON_TESTBED="$work/bin/testbed.sh" \
  "$script" < "$work/keys" > "$work/interrupt.out" 2>&1 3>&- 4>&- &
pid=$!
set +m
printf '%s' "$new_run$enter" >&3
if read -r -t 30 -u 4 _; then
  kill -INT "$pid"
  exec 3>&-
  wait "$pid"; status=$?
  check 'Ctrl-C ends the run with 130' 130 "$status"
  check 'Ctrl-C runs the reset of the area whose setup ran' 'fast,normal,unlock' "$(calls)"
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
