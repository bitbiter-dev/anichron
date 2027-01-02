#!/usr/bin/env bash
# Tests for stack-errors.sh. Run: scripts/verify.sh script-tests scripts/stack-errors.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

mkdir -p "$work/bin" "$work/scripts"
cp "$here/stack-errors.sh" "$work/scripts/"

# A fake docker that records its arguments and prints $work/<service>, its last
# argument, as that service's log.
cat > "$work/bin/docker" <<FAKE
#!/usr/bin/env bash
printf '%s\n' "\$*" >> "$work/args"
echo 'level=warning msg="TZ is not set"' >&2
case " \$* " in
  *' ps '*) [ ! -e "$work/fail-ps" ] || { echo 'no daemon' >&2; exit 3; }; cat "$work/running"; exit ;;
  *' stop '*) [ ! -e "$work/fail-stop" ] || { echo 'no daemon' >&2; exit 3; }; [ ! -e "$work/last" ] || cat "$work/last" >> "$work/anichron-worker"; exit ;;
esac
[ ! -e "$work/fail-\${!#}" ] || { echo 'no such project' >&2; exit 3; }
cat "$work/\${!#}"
FAKE
chmod +x "$work/bin/docker"

# entry <level> <category> <line>...: an entry as the console logger writes it.
entry() {
  printf '%s: %s[0]\n' "$1" "$2"
  shift 2
  printf '      %s\n' "$@"
}

reset() {
  rm -f "$work"/anichron-* "$work"/fail-* "$work/args" "$work/last"
  printf 'anichron-api\nanichron-db\nanichron-worker\n' > "$work/running"
  local service
  for service in anichron-migrate anichron-api anichron-worker; do
    entry info Microsoft.Hosting.Lifetime 'Application started.' > "$work/$service"
  done
  echo '[]' > "$work/scripts/stack-errors.json"
}
judge() { PATH="$work/bin:$PATH" "$work/scripts/stack-errors.sh" "$@"; }
stack=(-f one.yml -f two.yml)

echo 'the logs'

reset
assert_output 'a stack that logs no error passes, printing nothing' 0 '' judge e2e "${stack[@]}"
assert_eq "it stops the stack it is given, then reads the three services' logs" \
  'compose -f one.yml -f two.yml ps --status running --services
compose -f one.yml -f two.yml stop anichron-api anichron-worker
compose -f one.yml -f two.yml logs --no-color --no-log-prefix anichron-migrate
compose -f one.yml -f two.yml logs --no-color --no-log-prefix anichron-api
compose -f one.yml -f two.yml logs --no-color --no-log-prefix anichron-worker' "$(cat "$work/args")"

for service in anichron-migrate anichron-api anichron-worker; do
  for level in fail crit; do
    reset
    entry "$level" Mira.Scheduler 'Scheduling failed.' >> "$work/$service"
    assert_exit "an entry at $level of $service fails the run, with its service" 1 "$service: $level: Mira.Scheduler[0]
      Scheduling failed." judge e2e "${stack[@]}"
  done
done

reset
entry warn Mira.Scheduler 'fail: not really' >> "$work/anichron-worker"
assert_output 'a warning passes, whatever its text' 0 '' judge e2e "${stack[@]}"

reset
{ entry fail Mira.A 'first' '   at A()'; entry info Mira.B 'between'; entry fail Mira.C 'second'; } >> "$work/anichron-api"
out=$(judge e2e "${stack[@]}" 2>/dev/null)
assert_eq 'every error is printed whole, and nothing else' 'anichron-api: fail: Mira.A[0]
      first
         at A()
anichron-api: fail: Mira.C[0]
      second' "$out"

for death in 'Unhandled exception. System.InvalidOperationException: no' 'Process terminated. no' 'Stack overflow.' \
  'Fatal error. System.AccessViolationException: no'; do
  reset
  printf '%s\n   at Program.Main()\n' "$death" >> "$work/anichron-worker"
  assert_exit "a process that dies fails the run: ${death%%.*}" 1 "anichron-worker: $death
   at Program.Main()" judge e2e "${stack[@]}"
done

reset
entry fail Mira.Scheduler 'Stopping failed.' > "$work/last"
assert_exit 'an error of the shutdown fails the run' 1 'Stopping failed.' judge e2e "${stack[@]}"

for service in anichron-api anichron-worker; do
  reset
  sed -i.bak "/$service/d" "$work/running"
  assert_exit "a dead $service fails the run, whatever it logged" 1 "$service: died before the run was over" judge e2e "${stack[@]}"
done

echo 'what a run provokes'

allow() { printf '[{"runs": ["e2e"], "services": ["anichron-api"], "category": "Mira.A", "message": "%s", "reason": "a test"}]\n' "$1" > "$work/scripts/stack-errors.json"; }

reset
allow 'lost the race.*\\nduplicate key'
entry fail Mira.A 'lost the race of 3' 'duplicate key x' >> "$work/anichron-api"
assert_output 'an allowed error passes' 0 '' judge e2e "${stack[@]}"
assert_exit 'it is allowed only in the runs it names' 1 'lost the race' judge upgrade "${stack[@]}"

entry fail Mira.A 'lost the race of 3' 'disk full' >> "$work/anichron-api"
out=$(judge e2e "${stack[@]}" 2>/dev/null)
assert_eq 'another error beside it is still printed, alone' 'anichron-api: fail: Mira.A[0]
      lost the race of 3
      disk full' "$out"

reset
allow 'lost'
entry fail Mira.A 'nobody lost' >> "$work/anichron-api"
assert_exit 'the message is matched from its start' 1 'nobody lost' judge e2e "${stack[@]}"

reset
allow 'lost'
entry fail Mira.A.B 'lost' >> "$work/anichron-api"
assert_exit 'another category is not allowed' 1 'Mira.A.B' judge e2e "${stack[@]}"

reset
allow 'lost'
entry fail Mira.A 'lost' >> "$work/anichron-worker"
assert_exit 'another service is not allowed' 1 'anichron-worker: ' judge e2e "${stack[@]}"

reset
allow '[\\\\s\\\\S]*'
echo 'Unhandled exception. System.Exception: lost' >> "$work/anichron-api"
assert_exit 'a process that dies is never allowed' 1 'Unhandled exception' judge e2e "${stack[@]}"

assert_eq 'every allowed error names its runs, services, category, message and reason' '' \
  "$(jq -c '.[] | select((keys != ["category", "message", "reason", "runs", "services"]) or any(.[]; length == 0))' "$here/stack-errors.json")"

echo 'logs that say nothing'

for step in ps stop; do
  reset
  touch "$work/fail-$step"
  assert_exit "a failed docker compose $step is not a pass, and says why" 2 'no daemon' judge e2e "${stack[@]}"
done

for service in anichron-migrate anichron-api anichron-worker; do
  reset
  touch "$work/fail-$service"
  assert_exit "a log of $service docker cannot read is not a pass, and says why" 2 'no such project' judge e2e "${stack[@]}"

  reset
  : > "$work/$service"
  assert_exit "an empty log of $service is not a pass" 2 "the log of $service holds no log entry" judge e2e "${stack[@]}"
done

reset
echo '{"LogLevel":"Error"}' > "$work/anichron-api"
assert_exit 'a log in another format is not a pass' 2 'holds no log entry' judge e2e "${stack[@]}"

reset
echo 'not json' > "$work/scripts/stack-errors.json"
assert_exit 'an unreadable allowlist is not a pass' 2 'could not be judged' judge e2e "${stack[@]}"

echo 'a file'

reset
entry info Mira.A 'migrated' > "$work/migrate.log"
assert_output 'a log without an error passes' 0 '' judge upgrade --file anichron-migrate "$work/migrate.log"
assert_no_path 'it asks docker for nothing' "$work/args"
entry fail Mira.A 'no such column' >> "$work/migrate.log"
assert_exit 'an error in it fails with the service it is of' 1 'anichron-migrate: fail: Mira.A[0]' judge upgrade --file anichron-migrate "$work/migrate.log"
assert_exit 'a missing file is not a pass' 2 'could not be read' judge upgrade --file anichron-migrate "$work/none.log"

assert_exit 'a run alone is refused' 2 Usage judge e2e
assert_exit 'a file without its log is refused' 2 Usage judge e2e --file anichron-migrate

finish_tests
