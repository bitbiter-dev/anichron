#!/usr/bin/env bash
# Tests for testbed.sh. Run: scripts/testbed.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
failures=0
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }

# check <label> <expected> <actual>
check() {
  if [ "$2" = "$3" ]; then pass "$1"; else fail "$1" "$2" "$3"; fi
}

# The script runs from a copy, so its testbed/ is $work/repo/testbed, never the real one.
mkdir -p "$work/repo/scripts" "$work/repo/testbed" "$work/repo/tools/media" "$work/bin"
touch "$work/repo/tools/media/testbed.py"
cp "$here/testbed.sh" "$work/repo/scripts/testbed.sh"
script="$work/repo/scripts/testbed.sh"
testbed="$work/repo/testbed"

# A fake docker. Every call appends its arguments, one per line, then a blank line, to $work/calls.
# `compose up` also records the image and port it was given; psql records its stdin and prints
# $work/psql-out. With $work/no-api present, no container runs; with $work/db-tmpfs, the database is on
# tmpfs. With $work/up-fails, `up` fails; with $work/migrate-fails too, anichron-migrate exited 1.
cat > "$work/bin/docker" <<FAKE
#!/usr/bin/env bash
{ printf '%s\n' "\$@"; echo; } >> "$work/calls"
args=" \$* "
case "\$args" in
  *' ps -q anichron-api '*) [ -f "$work/no-api" ] || echo api-container ;;
  *' ps -q anichron-worker '*) [ -f "$work/no-api" ] || echo worker-container ;;
  *' ps -q anichron-db '*) [ -f "$work/no-api" ] || echo db-container ;;
  *' ps --all --format {{.ExitCode}} anichron-migrate '*) if [ -f "$work/migrate-fails" ]; then echo 1; else echo 0; fi ;;
  *' logs --no-color --tail '*' anichron-migrate '*) echo 'Npgsql.PostgresException: 42701: column "Opening" of relation "Users" already exists' ;;
  *' db-container ') [ -f "$work/db-tmpfs" ] && echo tmpfs ;;
  *' port anichron-api 8080 '*) echo 127.0.0.1:8123 ;;
  *' up '*)
    printf '%s %s\n' "\${DEVICE_API_IMAGE:-unset}" "\${DEVICE_PORT:-unset}" > "$work/up-env"
    [ ! -f "$work/up-fails" ] || exit 1 ;;
  *' psql '*)
    cat >> "$work/psql-in"
    if [ -s "$work/psql-queue" ]; then
      head -n 1 "$work/psql-queue"; sed -i.bak 1d "$work/psql-queue"
    else
      cat "$work/psql-out"
    fi ;;
  *' config --images '*) printf '%s\n' hub/anichron-api:edge hub/anichron-worker:edge postgres:17-alpine ;;
  *' config --format json '*) echo '{"services":{"anichron-db":{"image":"postgres:17-alpine"},"anichron-api":{"image":"hub/anichron-api:edge"},"anichron-worker":{"image":"hub/anichron-worker:edge"}},"volumes":{"device_throwaway_proxies":{"name":"src_device_throwaway_proxies"}}}' ;;
  ' image inspect hub/anichron-api:edge ') echo '[{"Config":{"Image":"sha256:1","Labels":{"org.opencontainers.image.revision":"new-api"}}}]' ;;
  ' image inspect hub/anichron-worker:edge ') echo '[{"Config":{"Image":"sha256:2","Labels":{"org.opencontainers.image.revision":"new-worker"}}}]' ;;
  ' inspect api-container ')
    image=anichron-api:local; [ -f "$work/api-edge" ] && image=hub/anichron-api:edge
    echo "[{\"Config\":{\"Image\":\"\$image\",\"Labels\":{}}}]" ;;
  ' inspect worker-container ') echo '[{"Config":{"Image":"hub/anichron-worker:edge","Labels":{"org.opencontainers.image.revision":"abc123"}}}]' ;;
esac
FAKE
chmod +x "$work/bin/docker"

# A fake sleep, so a wait loop only records its pauses.
cat > "$work/bin/sleep" <<FAKE
#!/usr/bin/env bash
echo "\$*" >> "$work/sleeps"
FAKE
chmod +x "$work/bin/sleep"

# A fake tailscale, so reload's announce never reaches a real one.
cat > "$work/bin/tailscale" <<'FAKE'
#!/usr/bin/env bash
[ "$1" = status ] && echo '{"Self":{"DNSName":"testbed.example."}}'
exit 0
FAKE
chmod +x "$work/bin/tailscale"

# A fake curl for setup: the admin, mira and alice sign in, and both have their storage config.
cat > "$work/bin/curl" <<'FAKE'
#!/usr/bin/env bash
case "${*: -1}" in
  */auth/login/mobile) body='{"accessToken":"token"}' ;;
  */users) body='[{"username":"mira","id":"m"},{"username":"alice","id":"a"}]' ;;
  *userId=m) body='[{"rootPath":"/data/originals/mira","id":"c"}]' ;;
  *userId=a) body='[{"rootPath":"/data/originals/alice","id":"d"}]' ;;
  *) body='{}' ;;
esac
printf '%s\n200' "$body"
FAKE
chmod +x "$work/bin/curl"

# run <args...>: runs the script; sets out and status.
run() {
  rm -f "$work/calls" "$work/up-env" "$work/psql-in" "$work/psql-queue" "$work/sleeps"
  out=$(PATH="$work/bin:$PATH" "$script" "$@" 2>&1); status=$?
}

# called <fragment>: whether a docker call held the fragment (its arguments joined by spaces).
called() {
  [ -f "$work/calls" ] && awk 'BEGIN { RS = ""; FS = "\n" } { $1 = $1; print }' "$work/calls" | grep -qF -- "$1"
}

echo "fast and normal"

run fast
check 'fast succeeds' 0 "$status"
check 'fast writes the knobs file' 'Jwt__AccessTokenMinutes=1' "$(grep AccessToken "$testbed/knobs.env")"
called 'up --detach --wait --no-deps --force-recreate anichron-api anichron-worker' \
  && pass 'fast recreates only the API and Worker' || fail 'fast recreates only the API and Worker' 'compose up ... --no-deps' "$(cat "$work/calls")"
check 'fast keeps the running API image and port' 'anichron-api:local 8123' "$(cat "$work/up-env")"
called "-f $work/repo/src/docker-compose.device.yml up --detach" \
  && pass 'fast uses the device compose' || fail 'fast uses the device compose' 'the device compose file' "$(cat "$work/calls")"

lease=$(sed -n 's/^Worker__WorkLeaseSeconds=//p' "$testbed/knobs.env")
[ -n "$lease" ] && awk -v l="$lease" 'BEGIN { exit !(l > 10 && l < 60) }' \
  && pass 'the fast lease stays above the Worker'"'"'s bound (10 s) and below the default' \
  || fail 'the fast lease stays above the Worker'"'"'s bound (10 s) and below the default' '10 < lease < 60' "$lease"
grace=$(sed -n 's/^Worker__WorkCancelGraceSeconds=//p' "$testbed/knobs.env")
[ -n "$grace" ] && awk -v g="$grace" -v l="$lease" 'BEGIN { exit !(g > 0 && g < l / 2) }' \
  && pass 'the fast cancel grace stays below half the fast lease' \
  || fail 'the fast cancel grace stays below half the fast lease' "0 < grace < $lease / 2" "$grace"
for key in Worker__IngestionRetryMaxDays Worker__WorkItemRetentionDays RateLimit__RefreshPermitLimit; do
  grep -q "^$key=" "$testbed/knobs.env" && pass "fast sets $key" || fail "fast sets $key" "$key=..." "$(cat "$testbed/knobs.env")"
done

run status
check 'status in fast mode prints the knobs and the build' \
  '{"build":{"api":{"image":"anichron-api:local","revision":null},"worker":{"image":"hub/anichron-worker:edge","revision":"abc123"}},"knobs":{"Jwt__AccessTokenMinutes":"1"}}' \
  "$(jq -c '.knobs |= {Jwt__AccessTokenMinutes}' <<<"$out")"

run normal
check 'normal succeeds' 0 "$status"
[ ! -e "$testbed/knobs.env" ] && pass 'normal deletes the knobs file' || fail 'normal deletes the knobs file' 'no knobs.env' 'knobs.env exists'
called 'up --detach --wait --no-deps --force-recreate anichron-api anichron-worker' \
  && pass 'normal recreates only the API and Worker' || fail 'normal recreates only the API and Worker' 'compose up ... --no-deps' "$(cat "$work/calls")"
check 'normal keeps the running API image and port' 'anichron-api:local 8123' "$(cat "$work/up-env")"

run status
check 'status in normal mode has no knobs' '{}' "$(jq -c .knobs <<<"$out")"

touch "$work/no-api"
run fast
check 'fast with no API running fails' 1 "$status"
[[ "$out" == *'run scripts/testbed.sh first'* ]] && pass 'and says to start the testbed' || fail 'and says to start the testbed' 'run scripts/testbed.sh first' "$out"
[ ! -e "$testbed/knobs.env" ] && pass 'and leaves no knobs file' || fail 'and leaves no knobs file' 'no knobs.env' 'knobs.env exists'
run status
check 'status with nothing running has no build' '{"api":null,"worker":null}' "$(jq -c .build <<<"$out")"
echo 'Jwt__AccessTokenMinutes=1' > "$testbed/knobs.env"
run normal
check 'normal with no API running fails' 1 "$status"
[ ! -e "$testbed/knobs.env" ] && pass 'and still deletes the knobs file, so the next start is normal' \
  || fail 'and still deletes the knobs file, so the next start is normal' 'no knobs.env' 'knobs.env exists'
rm "$work/no-api"

run fast extra
check 'fast takes no argument' 2 "$status"

echo "pull and reload"

# not_called <fragment>: no docker call held the fragment.
not_called() { ! called "$1"; }

touch "$work/api-edge"
run pull
check 'pull on edge succeeds' 0 "$status"
called 'docker-compose.device.yml pull --quiet' && not_called 'pull --quiet anichron-db' \
  && pass 'pull on edge pulls every image' || fail 'pull on edge pulls every image' 'compose pull --quiet' "$(cat "$work/calls")"
check 'pull prints the pulled images'"'"' build' \
  '{"api":{"image":"hub/anichron-api:edge","revision":"new-api"},"worker":{"image":"hub/anichron-worker:edge","revision":"new-worker"}}' "$out"
rm "$work/api-edge"

run pull
check 'pull with another API running succeeds' 0 "$status"
called 'pull --quiet anichron-db anichron-worker' \
  && pass 'pull leaves a running non-edge API image alone, without DEVICE_API_IMAGE' \
  || fail 'pull leaves a running non-edge API image alone, without DEVICE_API_IMAGE' 'pull --quiet anichron-db anichron-worker' "$(cat "$work/calls")"
check 'and prints no API' '{"api":null,"worker":{"image":"hub/anichron-worker:edge","revision":"new-worker"}}' "$out"

DEVICE_API_IMAGE=hub/anichron-api:edge run pull
called 'docker-compose.device.yml pull --quiet' && not_called 'pull --quiet anichron-db' \
  && pass 'DEVICE_API_IMAGE naming edge pulls the API too' || fail 'DEVICE_API_IMAGE naming edge pulls the API too' 'compose pull --quiet' "$(cat "$work/calls")"

run pull extra
check 'pull takes no argument' 2 "$status"

touch "$testbed/.env"; mkdir -p "$testbed/mira"
run reload
check 'reload with another API running succeeds' 0 "$status"
called 'pull --quiet anichron-db anichron-worker' \
  && pass 'reload pulls no API over a running non-edge one' \
  || fail 'reload pulls no API over a running non-edge one' 'pull --quiet anichron-db anichron-worker' "$(cat "$work/calls")"
check 'reload restarts the API on the image it runs now' 'anichron-api:local unset' "$(cat "$work/up-env")"

touch "$work/no-api"
run reload
check 'reload with nothing running stays on edge' 'unset unset' "$(cat "$work/up-env")"
rm "$work/no-api"

echo "branch runs"

# before <first> <second>: the first docker call holding the first fragment comes before the first holding the second.
before() {
  local lines first second
  lines="$(awk 'BEGIN { RS = ""; FS = "\n" } { $1 = $1; print }' "$work/calls")"
  first="$(grep -nF -- "$1" <<<"$lines" | head -n 1 | cut -d: -f1)"
  second="$(grep -nF -- "$2" <<<"$lines" | head -n 1 | cut -d: -f1)"
  [ -n "$first" ] && [ -n "$second" ] && [ "$first" -lt "$second" ]
}

full_up='docker-compose.device.yml up --detach --wait --quiet-pull'
kept_db="$full_up --no-deps anichron-migrate anichron-api anichron-worker"
new_run='volume rm --force src_device_throwaway_proxies'

# starts_new_run <label>: the last run ended every container, emptied the throwaway proxies, then started all.
starts_new_run() {
  check "$1 succeeds" 0 "$status"
  before 'docker-compose.device.yml down' "$new_run" && before "$new_run" "$full_up" && not_called "$kept_db" \
    && pass "$1 starts a new branch run: down, empty proxies, then every container" \
    || fail "$1 starts a new branch run: down, empty proxies, then every container" "down, $new_run, $full_up" "$(cat "$work/calls")"
}

# keeps_run <label>: the last run left the database container as it was.
keeps_run() {
  check "$1 succeeds" 0 "$status"
  called "$kept_db" && not_called 'docker-compose.device.yml down' && not_called 'volume rm' \
    && pass "$1 keeps the branch run's database and its users" \
    || fail "$1 keeps the branch run's database and its users" "$kept_db, no down" "$(cat "$work/calls")"
}

# on_edge <label>: the last run started every container on edge's named volumes.
on_edge() {
  check "$1 succeeds" 0 "$status"
  called "$full_up" && not_called "$kept_db" && not_called 'docker-compose.device.yml down' && not_called 'volume rm' \
    && pass "$1 starts every container" || fail "$1 starts every container" "$full_up" "$(cat "$work/calls")"
  check "$1 runs on edge's named volumes (DEVICE_API_IMAGE unset)" 'unset' "$(cut -d' ' -f1 "$work/up-env")"
}

touch "$work/api-edge"
run
on_edge 'up on edge'
DEVICE_API_IMAGE=hub/anichron-api:edge run
on_edge "up with DEVICE_API_IMAGE naming edge's image"
run reload
on_edge 'reload on edge'
run fast
check "fast on edge recreates the API and Worker on edge's named volumes" 'unset 8123' "$(cat "$work/up-env")"
run normal
check "normal on edge recreates the API and Worker on edge's named volumes" 'unset 8123' "$(cat "$work/up-env")"

DEVICE_API_IMAGE=anichron-api:pr-1 run
starts_new_run 'up on a branch image over edge'
check 'and runs the branch image' 'anichron-api:pr-1' "$(cut -d' ' -f1 "$work/up-env")"
rm "$work/api-edge"

touch "$work/no-api"
DEVICE_API_IMAGE=anichron-api:pr-1 run
starts_new_run 'up on a branch image with nothing running'
rm "$work/no-api"

touch "$work/db-tmpfs"
DEVICE_API_IMAGE=anichron-api:local run
keeps_run 'up on the branch image already running'
check 'and runs it' 'anichron-api:local' "$(cut -d' ' -f1 "$work/up-env")"
DEVICE_API_IMAGE=anichron-api:pr-2 run
starts_new_run 'up on another branch image'
run reload
keeps_run 'reload of a branch run'
check 'and restarts the branch image' 'anichron-api:local' "$(cut -d' ' -f1 "$work/up-env")"
for command in fast normal; do
  run $command
  check "$command on a branch run stays on its throwaway state" 'anichron-api:local 8123' "$(cat "$work/up-env")"
  not_called 'docker-compose.device.yml down' && pass 'and ends no container' || fail 'and ends no container' 'no down' "$(cat "$work/calls")"
done
rm "$work/db-tmpfs"

run reload
starts_new_run 'reload of a branch image whose database is not on tmpfs'

echo "a failed migrate"

touch "$work/up-fails" "$work/migrate-fails" "$work/api-edge"
for command in '' reload; do
  run $command
  label="${command:-up}"
  check "$label with a failed anichron-migrate fails" 1 "$status"
  [[ "$out" == *'42701: column "Opening"'* ]] && pass "and prints the end of migrate's log" || fail "and prints the end of migrate's log" '42701' "$out"
  [[ "$out" == *'scripts/testbed.sh reset'* ]] && pass 'and says to reset' || fail 'and says to reset' 'scripts/testbed.sh reset' "$out"
done
called 'logs --no-color --tail 30 anichron-migrate' && pass "the log's end is its last 30 lines" || fail "the log's end is its last 30 lines" '--tail 30' "$(cat "$work/calls")"
not_called 'down --volumes' && pass 'and nothing is reset' || fail 'and nothing is reset' 'no down --volumes' "$(cat "$work/calls")"
rm "$work/migrate-fails"
run
check 'up that fails with migrate done fails' 1 "$status"
[[ "$out" == *'the containers did not start'* && "$out" != *reset* ]] && pass 'and blames no migration' || fail 'and blames no migration' 'the containers did not start, no reset' "$out"
rm "$work/up-fails" "$work/api-edge"

echo "logs"

run logs 2026-12-09T23:59:58Z 2026-12-09T23:59:59Z
check 'logs succeeds' 0 "$status"
called "-f $work/repo/src/docker-compose.device.yml logs --no-color --timestamps --since 2026-12-09T23:59:58Z --until 2026-12-10T00:00:00Z anichron-api anichron-worker" \
  && pass 'logs reads the API and Worker, the until second included' \
  || fail 'logs reads the API and Worker, the until second included' '--until 2026-12-10T00:00:00Z' "$(cat "$work/calls")"
run logs 2026-12-09T23:59:58Z yesterday
check 'logs with an until that is no UTC time fails' 1 "$status"
run logs 2026-12-09T23:59:58Z
check 'logs takes two times' 2 "$status"

echo "SQL on the testbed's database"

psql_call="exec -T anichron-db psql -X -q -v ON_ERROR_STOP=1 -tA -F   -U anichron_device -d anichron -v"

# assert_sql <label> <command> <value> <statement fragment>: the value reaches psql only as :'name'.
assert_sql() {
  local label="$1" command="$2" value="$3" fragment="$4"
  echo '1 2' > "$work/psql-out"
  run "$command" "$value"
  check "$label succeeds" 0 "$status"
  called "$psql_call name=$value" \
    && pass "$label passes the value as a psql variable" || fail "$label passes the value as a psql variable" "$psql_call name=$value" "$(cat "$work/calls")"
  called "-f $work/repo/src/docker-compose.device.yml exec" \
    && pass "$label reaches only the device compose's database" || fail "$label reaches only the device compose's database" 'the device compose file' "$(cat "$work/calls")"
  grep -qF "$fragment" "$work/psql-in" \
    && pass "$label runs its statement" || fail "$label runs its statement" "$fragment" "$(cat "$work/psql-in")"
  grep -qF ":'name'" "$work/psql-in" && ! grep -qF "$value" "$work/psql-in" \
    && pass "$label never puts the value in the SQL" || fail "$label never puts the value in the SQL" ":'name' only" "$(cat "$work/psql-in")"
  run "$command"
  check "$label without a value is a usage error" 2 "$status"
  echo '0 0' > "$work/psql-out"
  run "$command" "$value"
  check "$label with nothing matching fails" 1 "$status"
}

assert_sql 'expire-session' expire-session "o'brien" 'UPDATE "RefreshTokens"'
grep -qF '"Username" = lower(trim(:'"'name'"'))' "$work/psql-in" \
  && pass 'expire-session matches the stored, trimmed and lowercased name' || fail 'expire-session matches the stored, trimmed and lowercased name' 'lower(trim(...))' "$(cat "$work/psql-in")"
grep -qF '"RevokedAt"' "$work/psql-in" \
  && fail 'expire-session moves ExpiresAt, never RevokedAt' 'no RevokedAt' "$(cat "$work/psql-in")" || pass 'expire-session moves ExpiresAt, never RevokedAt'
[[ "$out" == *"no user o'brien"* ]] && pass 'an unknown user is named' || fail 'an unknown user is named' "no user o'brien" "$out"

echo 3 > "$work/psql-out"
run unlock
check 'unlock succeeds' 0 "$status"
called "-f $work/repo/src/docker-compose.device.yml exec" \
  && pass "unlock reaches only the device compose's database" || fail "unlock reaches only the device compose's database" 'the device compose file' "$(cat "$work/calls")"
grep -qF 'DELETE FROM "SignInFailures"' "$work/psql-in" \
  && pass "unlock empties every name's count" || fail "unlock empties every name's count" 'DELETE FROM "SignInFailures"' "$(cat "$work/psql-in")"
[[ "$out" == *'cleared the wrong sign-in tries of 3 names'* ]] && pass 'unlock says how many names it cleared' || fail 'unlock says how many names it cleared' '3 names' "$out"
run unlock mira
check 'unlock takes no user' 2 "$status"

assert_sql 'due' due TokenCleanup 'make_interval(hours => s."IntervalHours")'
[[ "$out" == *'TokenCleanup is not a periodic kind'* ]] && pass 'an unknown kind is named' || fail 'an unknown kind is named' 'TokenCleanup is not a periodic kind' "$out"

# due_run <poll answers...>: runs due with the database's clock, a backdate of 3 items, then the polls.
due_run() {
  local queue="$work/queue"
  printf '%s\n' '2026-12-10 10:00:00+00' '1 3' "$@" > "$queue"
  echo 0 > "$work/psql-out"
  rm -f "$work/calls" "$work/up-env" "$work/psql-in" "$work/sleeps"
  mv "$queue" "$work/psql-queue"
  out=$(PATH="$work/bin:$PATH" "$script" due TokenCleanup 2>&1); status=$?
}

due_run 0 0 1
check 'due succeeds once the kind is queued' 0 "$status"
check 'due polls until then' 2 "$(wc -l < "$work/sleeps" | tr -d ' ')"
called "name=TokenCleanup -v since=2026-12-10 10:00:00+00" \
  && pass "due binds the database's time before the backdate as since" || fail "due binds the database's time before the backdate as since" 'since=2026-12-10 10:00:00+00' "$(cat "$work/calls")"
grep -qF '"RequestedAt" >= :'"'since'"'::timestamptz' "$work/psql-in" \
  && pass 'due counts items requested since the backdate' || fail 'due counts items requested since the backdate' 'RequestedAt >= since' "$(cat "$work/psql-in")"
[[ "$out" == *'TokenCleanup is queued (3 finished items backdated)'* ]] && pass 'due says the kind is queued' || fail 'due says the kind is queued' 'TokenCleanup is queued' "$out"

due_run
check 'due fails when the scheduler never queues the kind' 1 "$status"
[[ "$out" == *'TokenCleanup was not queued after the backdate'* ]] && pass 'due says the rule no longer matches' || fail 'due says the rule no longer matches' 'was not queued' "$out"
check 'due gives up after its tries' "$(sed -n 's/^due_tries=//p' "$script")" "$(wc -l < "$work/sleeps" | tr -d ' ')"

echo "library"

rm -f "$testbed/.stamp"
run
check 'a plain run succeeds' 0 "$status"
called 'python /tools/testbed.py generate' \
  && pass 'a first run generates the library' || fail 'a first run generates the library' 'testbed.py generate' "$(cat "$work/calls")"
echo 'def test_new(): pass' > "$work/repo/tools/media/test_testbed.py"
run
called 'python /tools/testbed.py checklist' && ! called 'python /tools/testbed.py generate' \
  && pass 'a changed test leaves the library and rewrites the checklist' \
  || fail 'a changed test leaves the library and rewrites the checklist' 'testbed.py checklist only' "$(cat "$work/calls")"
echo '# changed' >> "$work/repo/tools/media/testbed.py"
run
called 'python /tools/testbed.py generate' \
  && pass 'a changed generator generates the library again' || fail 'a changed generator generates the library again' 'testbed.py generate' "$(cat "$work/calls")"

echo "arities"
check 'arities lists every command a check may run, with its arguments, a scenario none' \
  '{"fast":0,"normal":0,"expire-session":1,"unlock":0,"due":1,"delete":0}' "$("$script" arities)"
check 'arities gives each named command its arguments' '{"due":1,"unlock":0}' "$("$script" arities due unlock)"
out=$("$script" arities unlock logs 2>&1); status=$?
check 'a name a check may not run fails arities' "2 not a command a check may run: logs" "$status $out"
"$script" unlock now >/dev/null 2>&1; status=$?
check 'a command with more arguments than its arity is a usage error' 2 "$status"
"$script" due >/dev/null 2>&1; status=$?
check 'a command with fewer arguments than its arity is a usage error' 2 "$status"

echo
if [ "$failures" -eq 0 ]; then
  echo 'all testbed tests passed'
else
  echo "$failures testbed test(s) failed"
  exit 1
fi
