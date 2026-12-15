#!/usr/bin/env bash
# Tests for with-lock.sh. Run: scripts/with-lock.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
script="$here/with-lock.sh"
failures=0
work=$(mktemp -d "${TMPDIR:-/tmp}/with-lock-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }

git init -q "$work/repo"
git -C "$work/repo" -c user.name=mira -c user.email=mira@example.org commit -q --allow-empty -m base
git -C "$work/repo" worktree add -q "$work/other" -b other
locks="$work/repo/.git/anichron-locks"

locked() { (cd "$1" && WITH_LOCK_POLL_SECONDS=0 "$script" "${@:2}"); }

# Fails the test instead of spinning when <condition> never holds.
within_seconds() {
  local deadline=$((SECONDS + $1))
  until eval "$2"; do
    [ "$SECONDS" -lt "$deadline" ] || return 1
  done
}

# Hands the command reading <fifo> its line: the write waits for the reader to
# open the fifo, so the line is never lost, and fails the test after 10 s.
release() {
  (echo go >"$1") &
  local writer=$!
  if ! within_seconds 10 "! kill -0 $writer 2>/dev/null"; then
    kill "$writer" 2>/dev/null
    fail "the command reading $(basename "$1") is released" 'it read the line' 'nobody opened the fifo'
  fi
  wait "$writer" 2>/dev/null
}

echo 'with-lock.sh'

queue="$locks/land.queue"
tickets() { find "$queue" -mindepth 1 -maxdepth 1 2>/dev/null | wc -l | tr -d ' '; }

out=$(locked "$work/repo" land sh -c 'echo ran; exit 3' 2>&1); status=$?
if [ "$status" -eq 3 ] && [ "$out" = ran ]; then pass 'runs the command and returns its status'; else fail 'runs the command and returns its status' 'exit 3, ran' "exit $status, $out"; fi
if [ "$(tickets)" -eq 0 ]; then pass 'leaves the queue afterwards'; else fail 'leaves the queue afterwards' 'no ticket left' "$(ls -la "$queue")"; fi

mkfifo "$work/release"
locked "$work/repo" land sh -c "cat '$work/release' >/dev/null" &
first=$!
within_seconds 10 '[ "$(tickets)" -eq 2 ]' || fail 'the first caller takes the lock' 'a ticket' 'none'
mkfifo "$work/release-second"
locked "$work/other" land sh -c "cat '$work/release-second' >/dev/null; echo second >>'$work/order'" 2>"$work/waiting-second" &
second=$!
within_seconds 10 "grep -q 'waiting for the land lock' '$work/waiting-second' 2>/dev/null" || fail 'a waiter says it waits' 'waiting for the land lock' 'nothing'
locked "$work/repo" land sh -c "echo third >>'$work/order'" 2>"$work/waiting-third" &
third=$!
within_seconds 10 "grep -q 'waiting for the land lock' '$work/waiting-third' 2>/dev/null" || fail 'a waiter says it waits' 'waiting for the land lock' 'nothing'
if [ ! -e "$work/order" ]; then pass 'another worktree waits while the lock is held'; else fail 'another worktree waits while the lock is held' 'no second run yet' "$(cat "$work/order")"; fi
if grep -Eq "behind 1, held by process [0-9]+: sh -c cat '$work/release'" "$work/waiting-second"; then pass 'the wait names its place and the holding command'; else fail 'the wait names its place and the holding command' "behind 1, held by process <pid>: sh -c cat '$work/release'" "$(cat "$work/waiting-second")"; fi
if grep -Eq "behind 2, held by process [0-9]+: sh -c cat" "$work/waiting-third"; then pass 'a later caller counts everyone ahead'; else fail 'a later caller counts everyone ahead' 'behind 2' "$(cat "$work/waiting-third")"; fi
release "$work/release"
wait "$first"
if within_seconds 10 "grep -Eq \"behind 1, held by process [0-9]+: sh -c cat '\$work/release-second'\" '$work/waiting-third'"; then pass 'a waiter says when its place changes'; else fail 'a waiter says when its place changes' "behind 1, held by process <pid>: sh -c cat '$work/release-second'" "$(cat "$work/waiting-third")"; fi
release "$work/release-second"
wait "$second" "$third"
if [ "$(tr '\n' ' ' <"$work/order" 2>/dev/null)" = 'second third ' ]; then pass 'waiters run in the order they arrived'; else fail 'waiters run in the order they arrived' 'second third' "$(cat "$work/order" 2>/dev/null)"; fi

rm -f "$work/order"
locked "$work/repo" land sh -c "cat '$work/release' >/dev/null" &
first=$!
within_seconds 10 '[ "$(tickets)" -eq 2 ]' || fail 'the holder takes a ticket' 'a ticket' 'none'
locked "$work/other" land sh -c "echo failed >>'$work/order'; exit 1" 2>/dev/null &
second=$!
within_seconds 10 '[ "$(tickets)" -eq 4 ]' || fail 'the second caller queues' 'a ticket' 'none'
locked "$work/repo" land sh -c "echo waiting >>'$work/order'" 2>/dev/null &
third=$!
within_seconds 10 '[ "$(tickets)" -eq 6 ]' || fail 'the third caller queues' 'a ticket' 'none'
release "$work/release"
wait "$first"
wait "$second"
locked "$work/other" land sh -c "echo again >>'$work/order'" 2>/dev/null
wait "$third"
if [ "$(tr '\n' ' ' <"$work/order" 2>/dev/null)" = 'failed waiting again ' ]; then pass 'a caller that runs again joins the back'; else fail 'a caller that runs again joins the back' 'failed waiting again' "$(cat "$work/order" 2>/dev/null)"; fi

sh -c 'exit 0' &
dead=$!
wait "$dead"
mkdir -p "$queue"
ln -s "$dead@gone" "$queue/0000000001"
out=$(locked "$work/repo" land echo ran 2>&1); status=$?
if [ "$status" -eq 0 ] && [[ "$out" == *"skipped process $dead in the land queue, which has exited"* ]] && [[ "$out" == *ran ]] && [ "$(tickets)" -eq 0 ]; then
  pass 'a ticket whose process has exited is skipped and removed'
else
  fail 'a ticket whose process has exited is skipped and removed' "skipped $dead, then ran" "exit $status, $out"
fi

touch "$queue/0000000007"
out=$(locked "$work/repo" land sh -c 'ls "$1"' sh "$queue" 2>&1); status=$?
if [ "$status" -eq 0 ] && [[ "$out" == *0000000008* ]]; then pass 'a file in the queue that is not a ticket is passed over'; else fail 'a file in the queue that is not a ticket is passed over' 'ran with ticket 0000000008' "exit $status, $out"; fi
rm "$queue/0000000007"

ln -s "$$@another-start" "$queue/0000000001"
out=$(locked "$work/repo" land echo ran 2>&1); status=$?
if [ "$status" -eq 0 ] && [[ "$out" == *"skipped process $$ in the land queue"* ]]; then
  pass 'a ticket whose PID now belongs to another process is skipped'
else
  fail 'a ticket whose PID now belongs to another process is skipped' "skipped $$" "exit $status, $out"
fi

locked "$work/repo" land sh -c "cat '$work/release' >/dev/null" &
first=$!
within_seconds 10 '[ "$(tickets)" -eq 2 ]' || fail 'the holder takes a ticket' 'a ticket' 'none'
(cd "$work/other" && WITH_LOCK_POLL_SECONDS=0 exec "$script" land echo never) 2>/dev/null &
waiter=$!
within_seconds 10 '[ "$(tickets)" -eq 4 ]' || fail 'the second caller queues' 'a ticket' 'none'
kill -TERM "$waiter"
wait "$waiter"; status=$?
if [ "$status" -eq 143 ] && [ "$(tickets)" -eq 2 ]; then pass 'a waiter stopped by a signal leaves the queue'; else fail 'a waiter stopped by a signal leaves the queue' 'exit 143, only the holder left' "exit $status, $(ls "$queue")"; fi
release "$work/release"
wait "$first"

(cd "$work/repo" && WITH_LOCK_POLL_SECONDS=0 exec "$script" land sh -c "trap 'echo stopped >\"$work/stopped\"; exit 5' TERM; touch \"$work/started\"; while :; do sleep 0.1; done") &
holder=$!
within_seconds 10 '[ -e "$work/started" ]' || fail 'the signalled command starts' 'started' 'never'
kill -TERM "$holder"
wait "$holder"; status=$?
if [ "$status" -eq 5 ] && [ "$(cat "$work/stopped" 2>/dev/null)" = stopped ]; then pass 'a TERM reaches the command, and its status is returned'; else fail 'a TERM reaches the command, and its status is returned' 'exit 5, stopped' "exit $status, $(cat "$work/stopped" 2>/dev/null)"; fi
if [ "$(tickets)" -eq 0 ]; then pass 'the lock is released once the signalled command has exited'; else fail 'the lock is released once the signalled command has exited' 'no ticket' "$(ls "$queue")"; fi

heavy="$locks/heavy.queue"
mkfifo "$work/release-a" "$work/release-b"
locked "$work/repo" heavy sh -c "cat '$work/release-a' >/dev/null" &
first=$!
within_seconds 10 '[ "$(find "$heavy" -mindepth 1 2>/dev/null | wc -l)" -eq 2 ]' || fail 'the first heavy caller takes a slot' 'a ticket' 'none'
locked "$work/other" heavy sh -c "echo second >'$work/heavy-second'; cat '$work/release-b' >/dev/null" 2>/dev/null &
second=$!
if within_seconds 10 "[ -s '$work/heavy-second' ]"; then pass 'heavy admits a second holder at once'; else fail 'heavy admits a second holder at once' second 'it waited'; fi
locked "$work/repo" heavy echo third >"$work/heavy-third" 2>"$work/heavy-waiting" &
third=$!
if within_seconds 10 "grep -q 'waiting for the heavy lock, behind 2' '$work/heavy-waiting'" && [ ! -s "$work/heavy-third" ]; then pass 'a third heavy caller waits for a slot'; else fail 'a third heavy caller waits for a slot' 'behind 2' "$(cat "$work/heavy-waiting")"; fi
release "$work/release-a"
wait "$first"
if within_seconds 10 "[ -s '$work/heavy-third' ]"; then pass 'it runs once a slot is free'; else fail 'it runs once a slot is free' third 'still waiting'; fi
release "$work/release-b"
wait "$second" "$third"

out=$(locked "$work/repo" other echo ran 2>&1)
if [ "$out" = ran ]; then pass 'locks with other names are independent'; else fail 'locks with other names are independent' ran "$out"; fi

out=$(locked "$work/repo" 'a/b' echo ran 2>&1); status=$?
if [ "$status" -eq 2 ] && [[ "$out" == *'invalid lock name'* ]]; then pass 'a name with a slash is a usage error'; else fail 'a name with a slash is a usage error' 'exit 2' "exit $status, $out"; fi

out=$(locked "$work/repo" land 2>&1); status=$?
if [ "$status" -eq 2 ]; then pass 'no command is a usage error'; else fail 'no command is a usage error' 'exit 2' "exit $status, $out"; fi

if [ "$failures" -gt 0 ]; then
  printf '\n%d failure(s)\n' "$failures"
  exit 1
fi
printf '\nall passed\n'
