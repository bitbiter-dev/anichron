#!/usr/bin/env bash
# Tests for testbed.sh. Run: scripts/testbed.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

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
# With $work/ps-fails or $work/port-fails, that compose command fails.
# Each container's environment is the lines of $work/api-env and $work/worker-env.
cat > "$work/bin/docker" <<FAKE
#!/usr/bin/env bash
env_of() { cat "$work/\$1-env" 2>/dev/null | jq -Rnc '[inputs]'; }
{ printf '%s\n' "\$@"; echo; } >> "$work/calls"
args=" \$* "
case "\$args" in
  *' ps -q '*) [ ! -f "$work/ps-fails" ] || exit 1 ;;&
  *' ps -q anichron-api '*) [ -f "$work/no-api" ] || echo api-container ;;
  *' ps -q anichron-worker '*) [ -f "$work/no-api" ] || echo worker-container ;;
  *' ps -q anichron-db '*) [ -f "$work/no-api" ] || echo db-container ;;
  *' ps --all --format {{.ExitCode}} anichron-migrate '*) if [ -f "$work/migrate-fails" ]; then echo 1; else echo 0; fi ;;
  *' logs --no-color --tail '*' anichron-migrate '*) echo 'Npgsql.PostgresException: 42701: column "Opening" of relation "Users" already exists' ;;
  *' db-container ') [ -f "$work/db-tmpfs" ] && echo tmpfs ;;
  *' port anichron-api 8080 '*) [ ! -f "$work/port-fails" ] || exit 1; echo 127.0.0.1:8123 ;;
  ' volume inspect '*) [ ! -f "$work/no-volume" ] || exit 1 ;;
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
  *' config --format json '*) echo '{"services":{"anichron-db":{"image":"postgres:17-alpine"},"anichron-api":{"image":"hub/anichron-api:edge"},"anichron-worker":{"image":"hub/anichron-worker:edge"}},"volumes":{"device_proxies":{"name":"src_device_proxies"},"device_throwaway_proxies":{"name":"src_device_throwaway_proxies"}}}' ;;
  ' image inspect hub/anichron-api:edge ') echo '[{"Config":{"Image":"sha256:1","Labels":{"org.opencontainers.image.revision":"new-api"}}}]' ;;
  ' image inspect hub/anichron-worker:edge ') echo '[{"Config":{"Image":"sha256:2","Labels":{"org.opencontainers.image.revision":"new-worker"}}}]' ;;
  ' inspect api-container ')
    image=anichron-api:local; [ -f "$work/api-edge" ] && image=hub/anichron-api:edge
    echo "[{\"Config\":{\"Image\":\"\$image\",\"Labels\":{},\"Env\":\$(env_of api)}}]" ;;
  ' inspect worker-container ') echo "[{\"Config\":{\"Image\":\"hub/anichron-worker:edge\",\"Labels\":{\"org.opencontainers.image.revision\":\"abc123\"},\"Env\":\$(env_of worker)}}]" ;;
esac
FAKE
chmod +x "$work/bin/docker"

# A fake sleep, so a wait loop only records its pauses.
cat > "$work/bin/sleep" <<FAKE
#!/usr/bin/env bash
echo "\$*" >> "$work/sleeps"
FAKE
chmod +x "$work/bin/sleep"

# A fake tailscale, so announce never reaches a real one. Records its calls in $work/tailscale-calls.
cat > "$work/bin/tailscale" <<FAKE
#!/usr/bin/env bash
echo "\$*" >> "$work/tailscale-calls"
[ "\$1" != status ] || [ ! -f "$work/tailscale-down" ] || exit 1
[ "\$1" = status ] && echo '{"Self":{"DNSName":"testbed.example."}}'
exit 0
FAKE
chmod +x "$work/bin/tailscale"

# A fake curl for setup: the admin, mira and alice sign in, and both have their storage config. A health
# check records its arguments in $work/health-calls, and fails with $work/unhealthy present.
cat > "$work/bin/curl" <<FAKE
#!/usr/bin/env bash
case "\${*: -1}" in
  */healthz) echo "\$*" >> "$work/health-calls"; [ ! -f "$work/unhealthy" ] || exit 22; exit 0 ;;
  */auth/login/mobile) body='{"accessToken":"token"}' ;;
  */users) body='[{"username":"mira","id":"m"},{"username":"alice","id":"a"}]' ;;
  *userId=m) body='[{"rootPath":"/data/originals/mira","id":"c"}]' ;;
  *userId=a) body='[{"rootPath":"/data/originals/alice","id":"d"}]' ;;
  *) body='{}' ;;
esac
printf '%s\n200' "\$body"
FAKE
chmod +x "$work/bin/curl"

# run <args...>: runs the script; sets out and status.
run() {
  rm -f "$work/calls" "$work/up-env" "$work/psql-in" "$work/psql-queue" "$work/sleeps" "$work/tailscale-calls" "$work/health-calls"
  out=$(PATH="$work/bin:$PATH" "$script" "$@" 2>&1); status=$?
}

# called <fragment>: whether a docker call held the fragment (its arguments joined by spaces).
called() {
  [ -f "$work/calls" ] && awk 'BEGIN { RS = ""; FS = "\n" } { $1 = $1; print }' "$work/calls" | grep -F -- "$1" >/dev/null
}

echo "fast and normal"

run fast
assert_eq 'fast succeeds' 0 "$status"
assert_eq 'fast writes the knobs file' 'Jwt__AccessTokenMinutes=1' "$(grep AccessToken "$testbed/knobs.env")"
called 'up --detach --wait --no-deps --force-recreate anichron-api anichron-worker' \
  && pass 'fast recreates only the API and Worker' || fail 'fast recreates only the API and Worker' 'compose up ... --no-deps' "$(cat "$work/calls")"
assert_eq 'fast keeps the running API image and port' 'anichron-api:local 8123' "$(cat "$work/up-env")"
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

# in_fast <api|worker>: that container's environment, as one recreated by fast.
in_fast() { { echo 'Jwt__Secret=secret'; cat "$testbed/knobs.env"; } > "$work/$1-env"; }
in_fast api; in_fast worker
run status
assert_eq 'status in fast mode prints the knobs and the build' \
  '{"build":{"api":{"image":"anichron-api:local","revision":null},"worker":{"image":"hub/anichron-worker:edge","revision":"abc123"}},"knobs":{"Jwt__AccessTokenMinutes":"1","Worker__IngestionRetryMaxDays":"0.0007","Worker__WorkLeaseSeconds":"15","Worker__WorkCancelGraceSeconds":"5","Worker__WorkItemRetentionDays":"0.0007","RateLimit__RefreshPermitLimit":"1000"}}' \
  "$out"

touch "$work/up-fails"
run normal
assert_eq 'a normal whose recreate fails, fails' 1 "$status"
rm "$work/up-fails"
for left in api worker; do
  rm "$work/api-env" "$work/worker-env" 2>/dev/null
  echo 'Jwt__AccessTokenMinutes=1' > "$work/$left-env"
  run status
  assert_eq "status shows the $left left fast, without a knobs file" '{"Jwt__AccessTokenMinutes":"1"}' "$(jq -c .knobs <<<"$out")"
done
rm "$work/worker-env"

run normal
assert_eq 'normal succeeds' 0 "$status"
[ ! -e "$testbed/knobs.env" ] && pass 'normal deletes the knobs file' || fail 'normal deletes the knobs file' 'no knobs.env' 'knobs.env exists'
called 'up --detach --wait --no-deps --force-recreate anichron-api anichron-worker' \
  && pass 'normal recreates only the API and Worker' || fail 'normal recreates only the API and Worker' 'compose up ... --no-deps' "$(cat "$work/calls")"
assert_eq 'normal keeps the running API image and port' 'anichron-api:local 8123' "$(cat "$work/up-env")"

run status
assert_eq 'status in normal mode has no knobs' '{}' "$(jq -c .knobs <<<"$out")"

touch "$work/no-api"
run fast
assert_eq 'fast with no API running fails' 1 "$status"
[[ "$out" == *'run scripts/testbed.sh first'* ]] && pass 'and says to start the testbed' || fail 'and says to start the testbed' 'run scripts/testbed.sh first' "$out"
[ ! -e "$testbed/knobs.env" ] && pass 'and leaves no knobs file' || fail 'and leaves no knobs file' 'no knobs.env' 'knobs.env exists'
run status
assert_eq 'status with nothing running has no build' '{"api":null,"worker":null}' "$(jq -c .build <<<"$out")"
echo 'Jwt__AccessTokenMinutes=1' > "$testbed/knobs.env"
run normal
assert_eq 'normal with no API running fails' 1 "$status"
[ ! -e "$testbed/knobs.env" ] && pass 'and still deletes the knobs file, so the next start is normal' \
  || fail 'and still deletes the knobs file, so the next start is normal' 'no knobs.env' 'knobs.env exists'
rm "$work/no-api"

run fast extra
assert_eq 'fast takes no argument' 2 "$status"

echo "pull and reload"

# not_called <fragment>: no docker call held the fragment.
not_called() { ! called "$1"; }

touch "$work/api-edge"
run pull
assert_eq 'pull on edge succeeds' 0 "$status"
called 'docker-compose.device.yml pull --quiet' && not_called 'pull --quiet anichron-db' \
  && pass 'pull on edge pulls every image' || fail 'pull on edge pulls every image' 'compose pull --quiet' "$(cat "$work/calls")"
assert_eq 'pull prints the pulled images'"'"' build' \
  '{"api":{"image":"hub/anichron-api:edge","revision":"new-api"},"worker":{"image":"hub/anichron-worker:edge","revision":"new-worker"}}' "$out"
rm "$work/api-edge"

run pull
assert_eq 'pull with another API running succeeds' 0 "$status"
called 'pull --quiet anichron-db anichron-worker' \
  && pass 'pull leaves a running non-edge API image alone, without DEVICE_API_IMAGE' \
  || fail 'pull leaves a running non-edge API image alone, without DEVICE_API_IMAGE' 'pull --quiet anichron-db anichron-worker' "$(cat "$work/calls")"
assert_eq 'and prints no API' '{"api":null,"worker":{"image":"hub/anichron-worker:edge","revision":"new-worker"}}' "$out"

DEVICE_API_IMAGE=hub/anichron-api:edge run pull
called 'docker-compose.device.yml pull --quiet' && not_called 'pull --quiet anichron-db' \
  && pass 'DEVICE_API_IMAGE naming edge pulls the API too' || fail 'DEVICE_API_IMAGE naming edge pulls the API too' 'compose pull --quiet' "$(cat "$work/calls")"

run pull extra
assert_eq 'pull takes no argument' 2 "$status"

touch "$testbed/.env"; mkdir -p "$testbed/mira"
run reload
assert_eq 'reload with another API running succeeds' 0 "$status"
called 'pull --quiet anichron-db anichron-worker' \
  && pass 'reload pulls no API over a running non-edge one' \
  || fail 'reload pulls no API over a running non-edge one' 'pull --quiet anichron-db anichron-worker' "$(cat "$work/calls")"
assert_eq 'reload restarts the API on the image it runs now' 'anichron-api:local unset' "$(cat "$work/up-env")"

touch "$work/no-api"
run reload
assert_eq 'reload with nothing running stays on edge' 'unset unset' "$(cat "$work/up-env")"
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
  assert_eq "$1 succeeds" 0 "$status"
  before 'docker-compose.device.yml down' "$new_run" && before "$new_run" "$full_up" && not_called "$kept_db" \
    && pass "$1 starts a new branch run: down, empty proxies, then every container" \
    || fail "$1 starts a new branch run: down, empty proxies, then every container" "down, $new_run, $full_up" "$(cat "$work/calls")"
}

# keeps_run <label>: the last run left the database container as it was.
keeps_run() {
  assert_eq "$1 succeeds" 0 "$status"
  called "$kept_db" && not_called 'docker-compose.device.yml down' && not_called 'volume rm' \
    && pass "$1 keeps the branch run's database and its users" \
    || fail "$1 keeps the branch run's database and its users" "$kept_db, no down" "$(cat "$work/calls")"
}

# on_edge <label>: the last run started every container on edge's named volumes.
on_edge() {
  assert_eq "$1 succeeds" 0 "$status"
  called "$full_up" && not_called "$kept_db" && not_called 'docker-compose.device.yml down' && not_called 'volume rm' \
    && pass "$1 starts every container" || fail "$1 starts every container" "$full_up" "$(cat "$work/calls")"
  assert_eq "$1 runs on edge's named volumes (DEVICE_API_IMAGE unset)" 'unset' "$(cut -d' ' -f1 "$work/up-env")"
}

touch "$work/api-edge"
run
on_edge 'up on edge'
own_edge='run --rm --user 0 --entrypoint sh -v src_device_proxies:/data/proxies hub/anichron-worker:edge -c chown -R "$APP_UID:$APP_UID" /data/proxies'
before "$own_edge" "$full_up" \
  && pass "up on edge gives edge's proxies volume to the Worker's uid first" \
  || fail "up on edge gives edge's proxies volume to the Worker's uid first" "$own_edge, then $full_up" "$(cat "$work/calls")"
touch "$work/no-volume"
run
not_called 'chown' && pass 'a proxies volume not made yet is left to the image' \
  || fail 'a proxies volume not made yet is left to the image' 'no chown' "$(cat "$work/calls")"
rm "$work/no-volume"
DEVICE_API_IMAGE=hub/anichron-api:edge run
on_edge "up with DEVICE_API_IMAGE naming edge's image"
run reload
on_edge 'reload on edge'
run fast
assert_eq "fast on edge recreates the API and Worker on edge's named volumes" 'unset 8123' "$(cat "$work/up-env")"
run normal
assert_eq "normal on edge recreates the API and Worker on edge's named volumes" 'unset 8123' "$(cat "$work/up-env")"

DEVICE_API_IMAGE=anichron-api:pr-1 run
starts_new_run 'up on a branch image over edge'
called '-v src_device_throwaway_proxies:/data/proxies' && not_called '-v src_device_proxies:' \
  && pass "a branch run gives its throwaway proxies volume to the Worker's uid" \
  || fail "a branch run gives its throwaway proxies volume to the Worker's uid" 'chown of src_device_throwaway_proxies' "$(cat "$work/calls")"
assert_eq 'and runs the branch image' 'anichron-api:pr-1' "$(cut -d' ' -f1 "$work/up-env")"
rm "$work/api-edge"

touch "$work/no-api"
DEVICE_API_IMAGE=anichron-api:pr-1 run
starts_new_run 'up on a branch image with nothing running'
rm "$work/no-api"

touch "$work/db-tmpfs"
DEVICE_API_IMAGE=anichron-api:local run
keeps_run 'up on the branch image already running'
assert_eq 'and runs it' 'anichron-api:local' "$(cut -d' ' -f1 "$work/up-env")"
DEVICE_API_IMAGE=anichron-api:pr-2 run
starts_new_run 'up on another branch image'
run reload
keeps_run 'reload of a branch run'
assert_eq 'and restarts the branch image' 'anichron-api:local' "$(cut -d' ' -f1 "$work/up-env")"
for command in fast normal; do
  run $command
  assert_eq "$command on a branch run stays on its throwaway state" 'anichron-api:local 8123' "$(cat "$work/up-env")"
  not_called 'docker-compose.device.yml down' && pass 'and ends no container' || fail 'and ends no container' 'no down' "$(cat "$work/calls")"
done
rm "$work/db-tmpfs"

run reload
starts_new_run 'reload of a branch image whose database is not on tmpfs'

echo "phone"

run phone
assert_eq 'phone succeeds' 0 "$status"
for line in 'Anichron testbed: https://testbed.example' 'admin  admin testbed passphrase' 'mira   mira testbed passphrase' 'alice  alice testbed passphrase'; do
  assert_contains "phone prints '$line'" "$line" "$out"
done
assert_contains_file "phone serves the running API's port" 'http://127.0.0.1:8123' "$work/tailscale-calls"
assert_contains_file "phone requests the served URL's health check" 'https://testbed.example/api/v1/healthz' "$work/health-calls"
assert_contains_file 'with a time limit' '--max-time' "$work/health-calls"
not_called ' up ' && pass 'and starts nothing' || fail 'and starts nothing' 'no up' "$(cat "$work/calls")"

printf '#!/usr/bin/env bash\necho "QR of ${*: -1}"\n' > "$work/bin/qrencode"
chmod +x "$work/bin/qrencode"
for command in phone reload ''; do
  run $command
  assert_contains "${command:-up} shows the URL as a QR code when qrencode is installed" 'QR of https://testbed.example' "$out"
done
rm "$work/bin/qrencode"

touch "$work/unhealthy"
run phone
assert_ran "phone fails when the URL's health check doesn't answer, naming it" 1 "https://testbed.example/api/v1/healthz doesn't answer" "$status" "$out"
rm "$work/unhealthy"

touch "$work/tailscale-down"
run phone
assert_ran 'phone without a Tailscale name says so' 1 'tailscale status failed' "$status" "$out"
assert_lacks 'and prints no URL' 'https://' "$out"
rm "$work/tailscale-down"

touch "$work/port-fails"
run phone
assert_eq "phone fails when the API's port can't be read" 1 "$status"
assert_no_path 'and serves nothing' "$work/tailscale-calls"
run normal
assert_eq "normal fails when the API's port can't be read" 1 "$status"
assert_no_path 'and recreates nothing' "$work/up-env"
rm "$work/port-fails"

touch "$work/ps-fails"
run status
assert_eq "status fails when the containers can't be listed" 1 "$status"
rm "$work/ps-fails"

touch "$work/no-api"
run phone
assert_ran 'phone with no API running fails' 1 "the API isn't running: run scripts/testbed.sh first" "$status" "$out"
assert_no_path 'and serves nothing' "$work/tailscale-calls"
rm "$work/no-api"
run phone extra
assert_eq 'phone takes no argument' 2 "$status"
out=$("$script" arities phone 2>&1); status=$?
assert_eq 'no check may run phone' "2 not a command a check may run: phone" "$status $out"

echo "a failed migrate"

touch "$work/up-fails" "$work/migrate-fails" "$work/api-edge"
for command in '' reload; do
  run $command
  label="${command:-up}"
  assert_eq "$label with a failed anichron-migrate fails" 1 "$status"
  [[ "$out" == *'42701: column "Opening"'* ]] && pass "and prints the end of migrate's log" || fail "and prints the end of migrate's log" '42701' "$out"
  [[ "$out" == *'scripts/testbed.sh reset'* ]] && pass 'and says to reset' || fail 'and says to reset' 'scripts/testbed.sh reset' "$out"
done
called 'logs --no-color --tail 30 anichron-migrate' && pass "the log's end is its last 30 lines" || fail "the log's end is its last 30 lines" '--tail 30' "$(cat "$work/calls")"
not_called 'down --volumes' && pass 'and nothing is reset' || fail 'and nothing is reset' 'no down --volumes' "$(cat "$work/calls")"
rm "$work/migrate-fails"
run
assert_eq 'up that fails with migrate done fails' 1 "$status"
[[ "$out" == *'the containers did not start'* && "$out" != *reset* ]] && pass 'and blames no migration' || fail 'and blames no migration' 'the containers did not start, no reset' "$out"
rm "$work/up-fails" "$work/api-edge"

echo "logs"

run logs 2026-12-09T23:59:58Z 2026-12-09T23:59:59Z
assert_eq 'logs succeeds' 0 "$status"
called "-f $work/repo/src/docker-compose.device.yml logs --no-color --timestamps --since 2026-12-09T23:59:58Z --until 2026-12-10T00:00:00Z anichron-api anichron-worker" \
  && pass 'logs reads the API and Worker, the until second included' \
  || fail 'logs reads the API and Worker, the until second included' '--until 2026-12-10T00:00:00Z' "$(cat "$work/calls")"
run logs 2026-12-09T23:59:58Z yesterday
assert_eq 'logs with an until that is no UTC time fails' 1 "$status"
run logs 2026-12-09T23:59:58Z
assert_eq 'logs takes two times' 2 "$status"

echo "SQL on the testbed's database"

psql_call="exec -T anichron-db psql -X -q -v ON_ERROR_STOP=1 -tA -F   -U anichron_device -d anichron -v"

# assert_sql <label> <command> <value> <statement fragment>: the value reaches psql only as :'name'.
assert_sql() {
  local label="$1" command="$2" value="$3" fragment="$4"
  echo '1 2' > "$work/psql-out"
  run "$command" "$value"
  assert_eq "$label succeeds" 0 "$status"
  called "$psql_call name=$value" \
    && pass "$label passes the value as a psql variable" || fail "$label passes the value as a psql variable" "$psql_call name=$value" "$(cat "$work/calls")"
  called "-f $work/repo/src/docker-compose.device.yml exec" \
    && pass "$label reaches only the device compose's database" || fail "$label reaches only the device compose's database" 'the device compose file' "$(cat "$work/calls")"
  grep -qF "$fragment" "$work/psql-in" \
    && pass "$label runs its statement" || fail "$label runs its statement" "$fragment" "$(cat "$work/psql-in")"
  grep -qF ":'name'" "$work/psql-in" && ! grep -qF "$value" "$work/psql-in" \
    && pass "$label never puts the value in the SQL" || fail "$label never puts the value in the SQL" ":'name' only" "$(cat "$work/psql-in")"
  run "$command"
  assert_eq "$label without a value is a usage error" 2 "$status"
  echo '0 0' > "$work/psql-out"
  run "$command" "$value"
  assert_eq "$label with nothing matching fails" 1 "$status"
}

assert_sql 'expire-session' expire-session "o'brien" 'UPDATE "RefreshTokens"'
grep -qF '"Username" = lower(trim(:'"'name'"'))' "$work/psql-in" \
  && pass 'expire-session matches the stored, trimmed and lowercased name' || fail 'expire-session matches the stored, trimmed and lowercased name' 'lower(trim(...))' "$(cat "$work/psql-in")"
grep -qF '"RevokedAt"' "$work/psql-in" \
  && fail 'expire-session moves ExpiresAt, never RevokedAt' 'no RevokedAt' "$(cat "$work/psql-in")" || pass 'expire-session moves ExpiresAt, never RevokedAt'
[[ "$out" == *"no user o'brien"* ]] && pass 'an unknown user is named' || fail 'an unknown user is named' "no user o'brien" "$out"

echo 3 > "$work/psql-out"
run unlock
assert_eq 'unlock succeeds' 0 "$status"
called "-f $work/repo/src/docker-compose.device.yml exec" \
  && pass "unlock reaches only the device compose's database" || fail "unlock reaches only the device compose's database" 'the device compose file' "$(cat "$work/calls")"
grep -qF 'DELETE FROM "SignInFailures"' "$work/psql-in" \
  && pass "unlock empties every name's count" || fail "unlock empties every name's count" 'DELETE FROM "SignInFailures"' "$(cat "$work/psql-in")"
[[ "$out" == *'cleared the wrong sign-in tries of 3 names'* ]] && pass 'unlock says how many names it cleared' || fail 'unlock says how many names it cleared' '3 names' "$out"
run unlock mira
assert_eq 'unlock takes no user' 2 "$status"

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
assert_eq 'due succeeds once the kind is queued' 0 "$status"
assert_eq 'due polls until then' 2 "$(wc -l < "$work/sleeps" | tr -d ' ')"
called "name=TokenCleanup -v since=2026-12-10 10:00:00+00" \
  && pass "due binds the database's time before the backdate as since" || fail "due binds the database's time before the backdate as since" 'since=2026-12-10 10:00:00+00' "$(cat "$work/calls")"
grep -qF '"RequestedAt" >= :'"'since'"'::timestamptz' "$work/psql-in" \
  && pass 'due counts items requested since the backdate' || fail 'due counts items requested since the backdate' 'RequestedAt >= since' "$(cat "$work/psql-in")"
[[ "$out" == *'TokenCleanup is queued (3 finished items backdated)'* ]] && pass 'due says the kind is queued' || fail 'due says the kind is queued' 'TokenCleanup is queued' "$out"

due_run
assert_eq 'due fails when the scheduler never queues the kind' 1 "$status"
[[ "$out" == *'TokenCleanup was not queued after the backdate'* ]] && pass 'due says the rule no longer matches' || fail 'due says the rule no longer matches' 'was not queued' "$out"
assert_eq 'due gives up after its tries' "$(sed -n 's/^due_tries=//p' "$script")" "$(wc -l < "$work/sleeps" | tr -d ' ')"

echo "library"

rm -f "$testbed/.stamp"
run
assert_eq 'a plain run succeeds' 0 "$status"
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
assert_eq 'arities lists every command a check may run, with its arguments, a scenario none' \
  '{"fast":0,"normal":0,"expire-session":1,"unlock":0,"due":1,"delete":0}' "$("$script" arities)"
assert_eq 'arities gives each named command its arguments' '{"due":1,"unlock":0}' "$("$script" arities due unlock)"
out=$("$script" arities unlock logs 2>&1); status=$?
assert_eq 'a name a check may not run fails arities' "2 not a command a check may run: logs" "$status $out"
"$script" unlock now >/dev/null 2>&1; status=$?
assert_eq 'a command with more arguments than its arity is a usage error' 2 "$status"
"$script" due >/dev/null 2>&1; status=$?
assert_eq 'a command with fewer arguments than its arity is a usage error' 2 "$status"

finish_tests
