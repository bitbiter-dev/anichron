#!/usr/bin/env bash
# Tests for testbed.sh. Run: scripts/verify.sh script-tests scripts/testbed.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# The script runs from a copy, so its testbed/ is $work/repo/testbed, never the real one.
mkdir -p "$work/repo/scripts" "$work/repo/testbed" "$work/repo/tools/media" "$work/bin"
touch "$work/repo/tools/media/testbed.py"
cp -R "$here/testbed.sh" "$here/testbed-nas.sh" "$here/testbed-check.sh" "$here/testbed-sql" "$work/repo/scripts/"
script="$work/repo/scripts/testbed.sh"
testbed="$work/repo/testbed"

# A fake docker. Every call appends its arguments, one per line, then a blank line, to $work/calls.
# `compose up` also records the image and port it was given; psql records its stdin and prints
# $work/psql-out. With $work/no-api present, no container runs; with $work/db-tmpfs, the database is on
# tmpfs. With $work/up-fails, `up` fails; with $work/migrate-fails too, anichron-migrate exited 1.
# `stop` and `start` of the API set and clear $work/api-stopped, and it runs no container meanwhile.
# The generator's `prepare` prints $work/prepare-out, by default that nothing changed, and fails with
# $work/prepare-fails present.
# A run that owns the proxies records its image in $work/own-image.
# With $work/ps-fails or $work/port-fails, that compose command fails.
# Each container's environment is the lines of $work/api-env and $work/worker-env.
# The generator's `scenarios` prints $work/scenarios-out, when given. Its `judge` keeps the snapshots it was given in
# $work/judged/<scenario>/ and prints $work/judge-<scenario>; it fails for the scenario $work/judge-breaks
# names. With $work/judge-signals, it sends the check TERM, and so does `down`.
# `up` records its project, folder, Worker image and knobs in $work/check-env, when TESTBED_DIR is set.
cat > "$work/bin/docker" <<FAKE
#!/usr/bin/env bash
env_of() { cat "$work/\$1-env" 2>/dev/null | jq -Rnc '[inputs]'; }
{ printf '%s\n' "\$@"; echo; } >> "$work/calls"
args=" \$* "
case "\$args" in
  *' ps -q '*) [ ! -f "$work/ps-fails" ] || exit 1 ;;&
  *' ps -q anichron-api '*) [ -f "$work/no-api" ] || [ -f "$work/api-stopped" ] || echo api-container ;;
  *' stop anichron-api '*) touch "$work/api-stopped" ;;
  *' start --wait anichron-api '*) rm -f "$work/api-stopped" ;;
  *' /tools/testbed.py cases '*) echo '["undated", "scenario-move"]' ;;
  *' /tools/testbed.py scenarios '*) cat "$work/scenarios-out" 2>/dev/null || echo '["move", "restore"]' ;;
  *' /tools/testbed.py generate --scenarios '*) mkdir "\$TESTBED_DIR/mira" ;;
  *' /tools/testbed.py runs '*) echo '[{"name":"move","date":"2026-09-10","crawls":1},{"name":"swap","date":"2026-09-26","crawls":2}]' ;;
  *' /tools/testbed.py judge '*)
    name="\${*: -1}"
    [ ! -f "$work/judge-breaks" ] || ! grep -qx "\$name" "$work/judge-breaks" || exit 1
    [ ! -f "$work/judge-signals" ] || kill -TERM "\${COMPOSE_PROJECT_NAME##*-}"
    mkdir -p "$work/judged/\$name"; cp "\$TESTBED_DIR/.check/"*.json "$work/judged/\$name/"
    cat "$work/judge-\$name" 2>/dev/null || true ;;
  *' down --volumes '*) [ ! -f "$work/judge-signals" ] || kill -TERM "\${COMPOSE_PROJECT_NAME##*-}" ;;
  *' /tools/testbed.py prepare '*) [ ! -f "$work/prepare-fails" ] || exit 1; cat "$work/prepare-out" 2>/dev/null || echo '{"changed": false, "hide": [], "star": []}' ;;
  *' ps -q anichron-worker '*) [ -f "$work/no-api" ] || echo worker-container ;;
  *' ps -q anichron-db '*) [ -f "$work/no-api" ] || echo db-container ;;
  *' ps --all --format {{.ExitCode}} anichron-migrate '*) if [ -f "$work/migrate-fails" ]; then echo 1; else echo 0; fi ;;
  *' logs --no-color --tail '*' anichron-migrate '*) echo 'Npgsql.PostgresException: 42701: column "Opening" of relation "Users" already exists' ;;
  *' db-container ') [ -f "$work/db-tmpfs" ] && echo tmpfs ;;
  *' port anichron-api 8080 '*) [ ! -f "$work/port-fails" ] || exit 1; echo 127.0.0.1:8123 ;;
  *' run '*' anichron-worker -c '*) echo "\${DEVICE_API_IMAGE:-unset}" > "$work/own-image" ;;
  *' up '*)
    printf '%s %s\n' "\${DEVICE_API_IMAGE:-unset}" "\${DEVICE_PORT:-unset}" > "$work/up-env"
    [ -z "\${TESTBED_DIR:-}" ] || printf '%s\n' "\$COMPOSE_PROJECT_NAME" "\$TESTBED_DIR" "\$DEVICE_WORKER_IMAGE" "\$(stat -c %a "\$TESTBED_DIR" 2>/dev/null || stat -f %Lp "\$TESTBED_DIR")" "\$(cat "\$TESTBED_DIR/knobs.env")" > "$work/check-env"
    [ ! -f "$work/up-fails" ] || exit 1 ;;
  *' psql '*)
    cat >> "$work/psql-in"
    if [ -s "$work/psql-queue" ]; then
      answer="\$(head -n 1 "$work/psql-queue")"; sed -i.bak 1d "$work/psql-queue"; echo "\$answer"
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

# A fake sleep, so a wait loop only records its pauses. With $work/sleep-holds, it lasts until that file goes.
cat > "$work/bin/sleep" <<FAKE
#!/usr/bin/env bash
echo "\$*" >> "$work/sleeps"
while [ -f "$work/sleep-holds" ]; do /bin/sleep 0.05; done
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

# A fake findmnt: prints $work/findmnt-out, the mount it finds, and fails without it, as the real one does
# when nothing is mounted there. Records its arguments in $work/findmnt-calls.
cat > "$work/bin/findmnt" <<FAKE
#!/usr/bin/env bash
echo "\$*" >> "$work/findmnt-calls"
[ -s "$work/findmnt-out" ] || exit 1
cat "$work/findmnt-out"
FAKE
chmod +x "$work/bin/findmnt"

# A fake curl: the admin, mira, alice and nora sign in, each has their storage config, and a crawl succeeds at
# once. Each call is recorded in $work/calls as `curl <method> <path>`. The finished work items are
# $work/finished-out, or $work/finished-out-2 for the page after it; with $work/no-login, nobody signs in,
# and with $work/alice-changed, alice only with her temporary password, until she changes it. With $work/scratch-user there is a
# user scratch, whose deletion answers 409 once per line of $work/scratch-running and then removes the user.
# mira's day shows m1, Hidden h1 and, on its next page, h2, and Removed r1, which has no thumbnail; the thumbnail of
# the id in $work/unserved is not served. The n-th crawl ingested n files.
# A health check records its arguments in $work/health-calls, and fails with $work/unhealthy present.
cat > "$work/bin/curl" <<FAKE
#!/usr/bin/env bash
method="\$3" url="\${*: -1}" code=200
printf '%s\n' curl "\$method" "\${url#*/api/v1}" '' >> "$work/calls"
thumbnail() { echo "{\"id\":\"\$1\",\"proxies\":{\"thumbnail\":\"proxies/\$1/thumbnail?v=1\"}}"; }
case "\$method \$url" in
  *'/proxies/'*) [[ "\$url" != *"/\$(cat "$work/unserved" 2>/dev/null || echo none)/"* ]] || exit 22; exit 0 ;;
  *'/flashbacks/on-this-day?date='*) body="{\"years\":[{\"assets\":[\$(thumbnail m1)]}]}" ;;
  *'/assets/hidden') body="{\"items\":[{\"asset\":\$(thumbnail h1)}],\"next\":\"a+b\"}" ;;
  *'/assets/hidden?after=a%2Bb') body="{\"items\":[{\"asset\":\$(thumbnail h2)}],\"next\":null}" ;;
  *'/assets/soft-deleted') body='{"items":[{"id":"r1","reason":"Missing","proxies":{"thumbnail":null}}],"next":null}' ;;
  *'/healthz') echo "\$*" >> "$work/health-calls"; [ ! -f "$work/unhealthy" ] || exit 22; exit 0 ;;
  *'/auth/login/mobile') body='{"accessToken":"token"}'; [ ! -f "$work/no-login" ] || { body='{}' code=401; }
    [ ! -f "$work/alice-changed" ] || [[ "\$*" != *'"alice"'* || "\$*" == *temporary* ]] || { body='{}' code=401; } ;;
  *'/users/me/password') body='{}'; rm -f "$work/alice-changed" ;;
  'DELETE '*/users/s)
    if [ -s "$work/scratch-running" ]; then
      code="\$(head -n 1 "$work/scratch-running")"; sed -i.bak 1d "$work/scratch-running"
      body='{"code":"internal"}'; [ "\$code" = 409 ] && body='{"code":"user_work_running"}'
    else
      code=204 body=''; rm "$work/scratch-user"
    fi ;;
  'POST '*/password-reset) body='{"temporaryPassword":"temporary"}' ;;
  'POST '*/users) touch "$work/scratch-user"; body='{"id":"s","temporaryPassword":"temporary"}' ;;
  'GET '*userId=s) body='[]' ;;
  *'/users')
    body='[{"username":"mira","id":"m"},{"username":"alice","id":"a"},{"username":"nora","id":"n"}]'
    [ -f "$work/scratch-user" ] && body='[{"username":"mira","id":"m"},{"username":"scratch","id":"s"}]' ;;
  *userId=m) body='[{"rootPath":"/data/originals/mira","id":"c"}]' ;;
  *userId=a) body='[{"rootPath":"/data/originals/alice","id":"d"}]' ;;
  *userId=n) body='[{"rootPath":"/data/originals/nas/nora","id":"e"}]' ;;
  *'group=Finished'*'after='*) body="\$(cat "$work/finished-out-2")" ;;
  *'group=Finished'*) body="\$(cat "$work/finished-out" 2>/dev/null || echo '{"items":[],"next":null}')" ;;
  *'/admin/work-items')
    echo >> "$work/crawls"; n="\$(wc -l < "$work/crawls" | tr -d ' ')"
    body="{\"id\":\"w\",\"status\":\"Succeeded\",\"result\":{\"ingested\":\$n}}"; [ -f "$work/crawl-fails" ] && body='{"id":"w","status":"Failed"}'
    [ -f "$work/crawl-incomplete" ] && body='{"id":"w","status":"Succeeded","result":{"reconciliation":{"skippedBecause":"IncompleteWalk"}}}' ;;
  *) body='{}' ;;
esac
printf '%s\n%s' "\$body" "\$code"
FAKE
chmod +x "$work/bin/curl"

# run <args...>: runs the script; sets out and status. psql answers the lines of $work/next-queue first, when given.
run() {
  rm -f "$work/calls" "$work/up-env" "$work/psql-in" "$work/psql-queue" "$work/sleeps" "$work/tailscale-calls" "$work/health-calls" \
    "$work/findmnt-calls"
  [ ! -f "$work/next-queue" ] || mv "$work/next-queue" "$work/psql-queue"
  out=$(PATH="$work/bin:$PATH" "$script" "$@" 2>&1); status=$?
}

# called <fragment>: whether a docker call held the fragment (its arguments joined by spaces).
called() {
  [ -f "$work/calls" ] && awk 'BEGIN { RS = ""; FS = "\n" } { $1 = $1; print }' "$work/calls" | grep -F -- "$1" >/dev/null
}

echo "fast and normal"

run fast
assert_eq 'fast succeeds' 0 "$status"
assert_eq 'fast writes the knobs file' 'Jwt__AccessTokenMinutes=0.25' "$(grep AccessToken "$testbed/knobs.env")"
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
  '{"build":{"api":{"image":"anichron-api:local","revision":null},"worker":{"image":"hub/anichron-worker:edge","revision":"abc123"}},"knobs":{"Jwt__AccessTokenMinutes":"0.25","Worker__IngestionRetryMaxDays":"0.0007","Worker__WorkLeaseSeconds":"15","Worker__WorkCancelGraceSeconds":"5","Worker__WorkItemRetentionDays":"0.0007","RateLimit__RefreshPermitLimit":"1000"}}' \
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
own='run --rm --no-deps -T --quiet-pull --user root --cap-add CHOWN --cap-add DAC_OVERRIDE --entrypoint sh anichron-worker -c mkdir -p /data/proxies/00 && chown -R "${WORKER_RUN_AS:-$APP_UID:$APP_UID}" /data/proxies'
before "$own" "$full_up" && pass "up on edge gives the proxies volume to the Worker's user first" \
  || fail "up on edge gives the proxies volume to the Worker's user first" "$own, then $full_up" "$(cat "$work/calls")"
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
assert_eq "a branch run gives its throwaway proxies volume to the Worker's user" 'anichron-api:pr-1' "$(cat "$work/own-image")"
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
run arities phone
assert_eq 'no step may run phone' "2 not a command a step may run: phone" "$status $out"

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

# assert_psql <label> <fragment>: the last run's statements held the fragment.
assert_psql() {
  grep -qF -- "$2" "$work/psql-in" && pass "$1" || fail "$1" "$2" "$(cat "$work/psql-in" 2>/dev/null)"
}

# assert_out <label> <fragment>: the last run printed the fragment.
assert_out() {
  [[ "$out" == *"$2"* ]] && pass "$1" || fail "$1" "$2" "$out"
}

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

assert_sql 'unsee' unsee "o'brien" 'DELETE FROM "SeenDays"'
assert_out 'and names an unknown user' "no user o'brien"
assert_psql 'and matches the stored, trimmed and lowercased name' '"Username" = lower(trim(:'"'name'"'))'
assert_sql 'unvisit' unvisit "o'brien" 'DELETE FROM "LibraryVisits"'
assert_sql 'default-settings' default-settings "o'brien" 'UPDATE "Users"'
settings=$(sed -n 's/^    [^/].* \([A-Za-z]*\) { get; set; }$/\1/p' "$here/../src/Anichron.Core/Domain/IUserSettings.cs")
assert_contains 'the settings are read' 'Language' "$settings"
for setting in $settings; do
  case "$setting" in
    Language) want='"Language" = NULL' ;;
    Glass) want='"Glass_Blur" = NULL, "Glass_Opacity" = NULL' ;;
    Story*Enabled) want="\"$setting\" = TRUE" ;;
    *) fail "default-settings resets $setting" 'its reset in default-settings.sql and its default here' 'neither'; continue ;;
  esac
  assert_psql "default-settings resets $setting" "$want"
done

echo '1 40 25' > "$work/psql-out"
run hide mira 25
assert_eq 'hide succeeds' 0 "$status"
called "$psql_call name=mira -v value=25" && pass 'hide binds the user and the count' \
  || fail 'hide binds the user and the count' 'name=mira -v value=25' "$(cat "$work/calls")"
assert_psql "hide leaves the feature folders' cases alone" "NOT LIKE 'features/%'"
assert_out 'hide says how many it hid' "hid 25 of mira's memories"
echo '1 12 0' > "$work/psql-out"
run hide mira 25
assert_eq 'hide fails when fewer are shown' 1 "$status"
assert_out 'and says how many there are' 'mira has only 12 memories to hide'
echo '0 0 0' > "$work/psql-out"
run hide nobody 25
assert_out 'hide names an unknown user' 'no user nobody'
for count in 0 -1 many 2.5; do
  run hide mira "$count"
  assert_eq "hide of $count memories is a usage error" 2 "$status"
done

assert_sql 'unhide' unhide "o'brien" 'SET "HiddenAt" = NULL'
assert_out 'and names an unknown user' "no user o'brien"

echo '1 1' > "$work/psql-out"
run failed-run
assert_eq 'failed-run succeeds' 0 "$status"
assert_psql 'failed-run fails the last item that succeeded' "WHERE \"Status\" = 'Succeeded' ORDER BY \"FinishedAt\" DESC LIMIT 1"
echo '0 0' > "$work/psql-out"
run failed-run
assert_eq 'failed-run with no succeeded item fails' 1 "$status"
assert_out 'and says so' 'no work item has succeeded yet'

run new-version
assert_eq 'new-version succeeds' 0 "$status"
called 'exec -T --user 0 anichron-api sh -c cd /app/wwwroot && rm -f sw.js.br sw.js.gz && echo "// $1" >>sw.js' \
  && pass 'new-version changes the served service worker and drops its compressed copies' \
  || fail 'new-version changes the served service worker and drops its compressed copies' 'exec ... sw.js' "$(cat "$work/calls")"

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

echo "scratch"

mkdir -p "$testbed/scratch/deep"; touch "$testbed/scratch/deep/a.jpg" "$testbed/scratch/.hidden" "$work/scratch-user"
printf '409\n409\n' > "$work/scratch-running"
run scratch
assert_eq 'scratch succeeds' 0 "$status"
[ ! -e "$work/scratch-user" ] && pass 'scratch deletes the user through the admin API' \
  || fail 'scratch deletes the user through the admin API' 'DELETE /users/s' "$(cat "$work/calls")"
assert_eq 'and asks again while work runs on it' 2 "$(wc -l < "$work/sleeps" | tr -d ' ')"
assert_eq 'and leaves an empty folder' '' "$(ls -A "$testbed/scratch")"
rmdir "$testbed/scratch"
run scratch
assert_eq 'scratch with no user scratch succeeds' 0 "$status"
not_called 'curl DELETE' && pass 'and deletes nobody' || fail 'and deletes nobody' 'no DELETE' "$(cat "$work/calls")"
[ -d "$testbed/scratch" ] && pass 'and makes the folder' || fail 'and makes the folder' "$testbed/scratch" "$(ls -A "$testbed")"
touch "$work/scratch-user"; echo 500 > "$work/scratch-running"
run scratch
assert_eq 'scratch fails at once on any other refusal' '1 0' "$status $(cat "$work/sleeps" 2>/dev/null | wc -l | tr -d ' ')"
rm -f "$work/scratch-user" "$work/scratch-running"
run scratch-user
assert_eq 'scratch-user succeeds' 0 "$status"
[ -e "$work/scratch-user" ] && pass 'scratch-user makes the user' || fail 'scratch-user makes the user' 'POST /users' "$(cat "$work/calls")"
[[ "$out" == *"scratch's passphrase is: "* ]] && pass 'and prints the passphrase' || fail 'and prints the passphrase' 'the passphrase' "$out"
called 'curl POST /admin/storage-configs' && fail 'and gives it no folder' 'no POST' "$(cat "$work/calls")" || pass 'and gives it no folder'
run scratch-folder
assert_eq 'scratch-folder succeeds' 0 "$status"
called 'curl DELETE /users/s' && pass 'scratch-folder starts from a new user' || fail 'scratch-folder starts from a new user' 'DELETE /users/s' "$(cat "$work/calls")"
called 'curl POST /admin/storage-configs' && pass 'and adds its folder' || fail 'and adds its folder' 'POST /admin/storage-configs' "$(cat "$work/calls")"
run scratch-folders
assert_eq 'scratch-folders succeeds' 0 "$status"
[ "$(grep -c "added scratch's storage config" <<<"$out")" = 2 ] && [ -d "$testbed/scratch-2" ] \
  && pass 'scratch-folders adds two folders' || fail 'scratch-folders adds two folders' 'two storage configs' "$out"
rm -f "$work/scratch-user"

echo "passphrases"

run passphrases
assert_eq 'passphrases succeeds' 0 "$status"
called 'curl POST /users/a/password-reset' && fail 'passphrases leaves one that signs in' 'no reset' "$(cat "$work/calls")" || pass 'passphrases leaves one that signs in'
touch "$work/alice-changed"
run passphrases
assert_eq 'passphrases succeeds after a changed one' 0 "$status"
called 'curl POST /users/a/password-reset' && called 'curl POST /users/me/password' \
  && pass 'and sets it again' || fail 'and sets it again' 'POST /users/a/password-reset, /users/me/password' "$(cat "$work/calls")"
rm -f "$work/alice-changed"

echo "outage"

# eventually <command...>: waits for the detached timer to make the command succeed.
eventually() {
  local tries
  for ((tries = 0; tries < 200; tries++)); do
    "$@" && return
    /bin/sleep 0.05
  done
  return 1
}
api_runs() { [ ! -e "$work/api-stopped" ]; }
outage_over() { api_runs && [ ! -e "$testbed/.outage" ]; }

run outage-end
assert_eq 'outage-end with no outage succeeds' 0 "$status"
[ ! -e "$work/calls" ] && pass 'and touches no container' || fail 'and touches no container' 'no calls' "$(cat "$work/calls")"

touch "$work/sleep-holds"
run outage 45
assert_eq 'outage succeeds before it ends' 0 "$status"
! api_runs && pass 'outage stops the API' || fail 'outage stops the API' 'compose stop anichron-api' "$(cat "$work/calls")"
first="$(cat "$testbed/.outage")"
kill -0 "$first" && pass 'and leaves its timer running' || fail 'and leaves its timer running' 'a live pid' "$first"
eventually test -s "$work/sleeps"
assert_eq 'for the seconds given' 45 "$(cat "$work/sleeps")"
run outage 60
gone() { ! kill -0 "$first" 2>/dev/null; }
eventually gone && pass 'a second outage replaces the timer' || fail 'a second outage replaces the timer' "$first ended" 'it runs'
! api_runs && pass 'and the API stays stopped' || fail 'and the API stays stopped' stopped running
first="$(cat "$testbed/.outage")"
run outage-end
assert_eq 'outage-end succeeds' 0 "$status"
outage_over && pass 'outage-end starts the API' || fail 'outage-end starts the API' 'start --wait anichron-api' "$(cat "$work/calls")"
eventually gone && pass 'and ends the timer' || fail 'and ends the timer' "$first ended" 'it runs'

run outage 45
rm "$work/sleep-holds"
eventually outage_over && pass 'an outage ends on its own' || fail 'an outage ends on its own' 'the API started' "$(cat "$work/calls")"

/bin/sleep 30 & other=$!
echo "$other" > "$testbed/.outage"
run outage-end
kill -0 "$other" 2>/dev/null && pass "a stale pid's new process is left alone" || fail "a stale pid's new process is left alone" "$other alive" 'killed'
kill "$other"
outage_over && pass 'and the API is started' || fail 'and the API is started' 'start --wait anichron-api' "$(cat "$work/calls")"

touch "$work/no-api"
run outage 45
assert_eq 'outage with no API running fails' 1 "$status"
[ ! -e "$testbed/.outage" ] && pass 'and leaves no timer' || fail 'and leaves no timer' 'no .outage' 'one'
rm "$work/no-api"
run outage never
assert_eq 'outage of no number of seconds is a usage error' 2 "$status"

echo "scenarios"

crawl_call='curl POST /admin/work-items'
move_call='python /tools/testbed.py scenario move'
crawls() { grep -c '^/admin/work-items$' "$work/calls"; }
echo '1 1' > "$work/psql-out"
run move
assert_eq 'a scenario on a library no crawl is known to have read crawls it twice, then what it did' '0 3' "$status $(crawls)"
run move
assert_eq 'a scenario on its Before state succeeds' 0 "$status"
before 'python /tools/testbed.py prepare move' "$move_call" && before "$move_call" "$crawl_call" \
  && pass 'it is prepared, runs, then is crawled' || fail 'it is prepared, runs, then is crawled' "prepare, $move_call, $crawl_call" "$(cat "$work/calls")"
assert_eq 'and crawls once' 1 "$(grep -c '^/admin/work-items$' "$work/calls")"
not_called 'psql' && pass 'a scenario with no Before state writes no row' || fail 'a scenario with no Before state writes no row' 'no psql' "$(cat "$work/calls")"

echo '{"changed": true, "hide": ["features/a.jpg"], "star": ["features/b.jpg"]}' > "$work/prepare-out"
echo '1 2 2' > "$work/psql-out"
run move
assert_eq 'a scenario run again succeeds' 0 "$status"
before "$crawl_call" 'psql' && before 'psql' "$move_call" \
  && pass 'it crawls the reset folder, then sets the Before state, then acts' \
  || fail 'it crawls the reset folder, then sets the Before state, then acts' "$crawl_call, psql, $move_call" "$(cat "$work/calls")"
assert_eq 'and crawls twice for the reset, once for what it did' 3 "$(grep -c '^/admin/work-items$' "$work/calls")"
called 'name=mira -v value={"features/a.jpg":"hide","features/b.jpg":"star"}' && pass 'the paths reach psql as a value' \
  || fail 'the paths reach psql as a value' 'value={...}' "$(cat "$work/calls")"
echo '1 2 1' > "$work/psql-out"
run move
assert_eq 'a Before path that is no asset fails' 1 "$status"
not_called "$move_call" && pass 'and the scenario does not run' || fail 'and the scenario does not run' "no $move_call" "$(cat "$work/calls")"
rm "$work/prepare-out"

touch "$work/prepare-fails"
run move
assert_eq 'a scenario whose files cannot be put back fails' 1 "$status"
rm "$work/prepare-fails"
echo '1 1' > "$work/psql-out"
run move
assert_eq 'and the next run crawls what was put back, twice, then what it did' '0 3' "$status $(grep -c '^/admin/work-items$' "$work/calls")"

echo '{"changed": true, "hide": [], "star": []}' > "$work/prepare-out"
touch "$work/crawl-fails"
run move
assert_eq 'a scenario whose restored folder is not crawled fails' 1 "$status"
not_called "$move_call" && pass 'and does not run' || fail 'and does not run' "no $move_call" "$(cat "$work/calls")"
rm "$work/crawl-fails" "$work/prepare-out"
run move
assert_eq 'and the next run crawls the folder it finds restored' '0 3' "$status $(grep -c '^/admin/work-items$' "$work/calls")"
run move
assert_eq 'and the one after that only what it did' '0 1' "$status $(crawls)"

rm "$testbed/.stamp"
run
assert_eq 'a plain run that generates the library again succeeds' 0 "$status"
run move
assert_eq 'and the next scenario crawls what it wrote first' '0 3' "$status $(crawls)"

echo another-database > "$testbed/.crawled"
run restore
assert_eq "a crawl of another database's library is not this one's" '0 3' "$status $(crawls)"

touch "$work/crawl-fails"
run move
assert_eq 'a scenario whose own crawl fails fails' 1 "$status"
called "$move_call" && pass 'after it ran' || fail 'after it ran' "$move_call" "$(cat "$work/calls")"
rm "$work/crawl-fails"
run restore
assert_eq 'and the one that continues from it crawls first' '0 3' "$status $(crawls)"

run move now
assert_ran 'a scenario takes no argument' 2 'usage: scripts/testbed.sh move' "$status" "$out"
run nonsense mira
assert_ran 'an unknown command with an argument is a usage error that lists the scenarios' 2 'scenarios: move, restore' "$status" "$out"
run nonsense
assert_eq 'an unknown command is a usage error' 2 "$status"
assert_out 'and lists the scenarios' 'scenarios: move, restore'
assert_out 'and prints the commands' 'scripts/testbed.sh arities [command]...'
for flag in -h --help; do
  run "$flag"
  assert_ran "$flag prints the commands" 0 'scripts/testbed.sh hide <user> <count>' "$status" "$out"
  assert_out 'and the header' 'The device compose (src/docker-compose.device.yml)'
  assert_out 'and the NAS drill' "nora's step         creates nora"
  assert_lacks 'and no code' 'set -euo' "$out"
done

echo "baseline"

echo '1 1' > "$work/psql-out"
echo 'Jwt__AccessTokenMinutes=1' > "$testbed/knobs.env"
echo '{"changed": true, "hide": [], "star": []}' > "$work/prepare-out"
touch "$work/api-stopped" "$testbed/.outage" "$work/crawl-fails"
echo mira/features/scenarios/move > "$testbed/.scenarios"
run baseline
assert_eq 'baseline whose crawl fails fails' 1 "$status"
[ -s "$testbed/.scenarios" ] && pass 'and keeps the marks, so the next one crawls' \
  || fail 'and keeps the marks, so the next one crawls' 'a mark' 'none'
rm "$work/crawl-fails"
touch "$work/api-stopped" "$testbed/.outage"
echo 'Jwt__AccessTokenMinutes=1' > "$testbed/knobs.env"
run baseline
[ ! -s "$testbed/.scenarios" ] && pass 'baseline empties the marks once crawled' || fail 'baseline empties the marks once crawled' 'none' 'a mark'
assert_eq 'baseline succeeds' 0 "$status"
outage_over && pass 'baseline ends an outage' || fail 'baseline ends an outage' 'the API started' "$(cat "$work/calls")"
[ ! -e "$testbed/knobs.env" ] && pass 'and returns to normal mode' || fail 'and returns to normal mode' 'no knobs.env' 'one'
before 'python /tools/testbed.py prepare' "$crawl_call" && pass 'and undoes the scenarios, then crawls' \
  || fail 'and undoes the scenarios, then crawls' "prepare, $crawl_call" "$(cat "$work/calls")"
for user in mira alice; do
  assert_eq "and resets four things of $user" 4 "$(grep -c "^name=$user\$" "$work/calls")"
done
for statement in '"HiddenAt" = NULL' 'DELETE FROM "SeenDays"' 'DELETE FROM "LibraryVisits"' '"Language" = NULL' 'DELETE FROM "SignInFailures"'; do
  assert_psql "baseline runs $statement" "$statement"
done
grep -q 'RefreshTokens\|SecurityStamp' "$work/psql-in" && fail 'baseline signs no device out' 'no RefreshTokens' "$(cat "$work/psql-in")" \
  || pass 'baseline signs no device out'
not_called 'down' && pass 'and wipes nothing' || fail 'and wipes nothing' 'no down' "$(cat "$work/calls")"
rm "$work/prepare-out"
run baseline
not_called "$crawl_call" && pass 'baseline with nothing to undo does not crawl' || fail 'baseline with nothing to undo does not crawl' "no $crawl_call" "$(cat "$work/calls")"

echo "the NAS drill"

nas_compose='-f '"$work/repo/src/docker-compose.nas.yml"
mkdir -p "$work/nasdir/nora" "$testbed/mira/2024"
echo still > "$testbed/mira/2024/a.jpg"
canon="$(cd "$work/nasdir" && pwd -P)"
share="$canon/nora"
grep -v '^NAS_DIR=' "$testbed/.env" > "$work/env-before" || true
cp "$work/env-before" "$testbed/.env"
echo 'JWT_SECRET=kept' >> "$testbed/.env"

run fast
not_called "$nas_compose" && pass 'without NAS_DIR, compose leaves the NAS override out' \
  || fail 'without NAS_DIR, compose leaves the NAS override out' "no $nas_compose" "$(cat "$work/calls")"
run phone
assert_lacks 'and the logins leave nora out' 'nora' "$out"

# nas_fails <label> <findmnt line> <message>: nas on that mount fails with the message and leaves testbed/.env as it was.
nas_fails() {
  printf '%s' "$2" > "$work/findmnt-out"
  cp "$testbed/.env" "$work/env-was"
  run nas "$work/nasdir"
  assert_ran "$1" 1 "$3" "$status" "$out"
  assert_eq 'and leaves testbed/.env as it was' "$(cat "$work/env-was")" "$(cat "$testbed/.env")"
}
nas_fails 'nas on a folder that is no mount point fails' '' "$share is not a mount point: mount the NAS share there"
nas_fails 'nas on a hard NFS mount fails' 'nfs4 rw,vers=4.2,hard,proto=tcp' "$share is mounted hard: remount it soft"
nas_fails 'nas on a hard SMB mount fails' 'cifs rw,vers=3.1.1,hard' "$share is mounted hard: remount it soft"
nas_fails 'nas on a local disk fails' 'ext4 rw,relatime' "$share is a ext4 mount, not NFS or SMB"
assert_contains_file 'the mount is read without resolving the path' "-n -r -C -M $share -o FSTYPE,OPTIONS" "$work/findmnt-calls"
echo 'nfs4 rw,soft,timeo=50' > "$work/findmnt-out"
touch "$work/no-api"
nas_fails 'nas with no API running fails' 'nfs4 rw,soft,timeo=50' "the API isn't running"
rm "$work/no-api"
run nas "$work/missing"
assert_ran 'nas on a missing folder fails' 1 "$work/missing is not a folder" "$status" "$out"
mkdir -p "$work/with space/nora"
run nas "$work/with space"
assert_ran 'nas on a path a compose .env cannot hold fails' 1 "the folder's path may hold only" "$status" "$out"
run nas
assert_ran 'nas takes the folder' 2 'usage: scripts/testbed.sh nas <dir>' "$status" "$out"

touch "$work/crawl-fails"
echo 'config-1 0' > "$work/next-queue"
run nas "$work/nasdir/"
assert_eq "nas whose crawl of nora's library fails, fails" 1 "$status"
grep -qF 'INSERT INTO "Interactions"' "$work/psql-in" && fail 'and marks nothing' 'no INSERT' "$(cat "$work/psql-in")" \
  || pass 'and marks nothing'
rm "$work/crawl-fails" "$share/.anichron-seeded"
cp "$work/env-before" "$testbed/.env"
echo 'JWT_SECRET=kept' >> "$testbed/.env"

touch "$work/crawl-incomplete"
echo 'config-1 0' > "$work/next-queue"
run nas "$work/nasdir/"
assert_eq "nas whose crawl read only part of nora's library succeeds" 0 "$status"
assert_out 'and says why it marks nothing' "her crawl did not read her whole library (IncompleteWalk)"
grep -qF 'INSERT INTO "Interactions"' "$work/psql-in" && fail 'and marks nothing' 'no INSERT' "$(cat "$work/psql-in")" \
  || pass 'and marks nothing'
[ ! -s "$testbed/.nora-crawled" ] && pass 'and records no crawl' || fail 'and records no crawl' 'none' "$(cat "$testbed/.nora-crawled")"
rm "$work/crawl-incomplete" "$share/.anichron-seeded"
cp "$work/env-before" "$testbed/.env"
echo 'JWT_SECRET=kept' >> "$testbed/.env"

printf 'config-1 0\n1 10 4\n' > "$work/next-queue"
run nas "$work/nasdir/"
assert_eq 'nas on a soft NFS mount succeeds' 0 "$status"
assert_eq 'and writes the canonical folder to testbed/.env, keeping the rest' \
  "$(cat "$work/env-before"; echo 'JWT_SECRET=kept'; echo "NAS_DIR=$canon")" "$(cat "$testbed/.env")"
assert_eq 'which only its owner reads' 600 "$(stat -c %a "$testbed/.env" 2>/dev/null || stat -f %Lp "$testbed/.env")"
called "$nas_compose up --detach --wait --no-deps --force-recreate anichron-api anichron-worker" \
  && pass 'and recreates the API and Worker under the NAS override' \
  || fail 'and recreates the API and Worker under the NAS override' "$nas_compose up ... --force-recreate" "$(cat "$work/calls")"
[ -d "$testbed/nas" ] && pass "and makes the override's mount point" || fail "and makes the override's mount point" "$testbed/nas" 'none'
called 'curl GET /admin/storage-configs?userId=n' && pass "and sets nora up" \
  || fail "and sets nora up" 'GET /admin/storage-configs?userId=n' "$(cat "$work/calls")"
assert_eq "and copies mira's library to the share" still "$(cat "$share/2024/a.jpg" 2>/dev/null)"
assert_file 'and marks it seeded' "$share/.anichron-seeded"
called 'curl POST /admin/work-items' && pass "and crawls nora's library, which no crawl has read whole" \
  || fail "and crawls nora's library, which no crawl has read whole" 'POST /admin/work-items' "$(cat "$work/calls")"
assert_contains 'naming her' "crawling nora's library" "$out"
assert_psql 'and likes, stars and hides her memories on strides' 'n % 5 = 1 AS "IsStarred", n % 3 = 0 AS "IsLiked", CASE WHEN n % 7 = 2 THEN now() END'
assert_psql 'as an upsert' 'ON CONFLICT ("UserId", "AssetId") DO UPDATE'
assert_psql 'leaving Live Photo videos out' 'NOT a."IsLivePhotoVideo"'
assert_out 'and says how many' "liked, starred or hid 4 of nora's memories"
assert_out 'and prints her login' 'nora   nora testbed passphrase'

rm "$share/2024/a.jpg"
printf 'config-1 4\n' > "$work/next-queue"
run
assert_eq 'a plain run with NAS_DIR succeeds' 0 "$status"
called "$nas_compose up --detach --wait --quiet-pull" && pass 'under the NAS override' \
  || fail 'under the NAS override' "$nas_compose up" "$(cat "$work/calls")"
assert_no_path 'and copies nothing again to a seeded share' "$share/2024/a.jpg"
not_called 'curl POST /admin/work-items' && pass 'and does not crawl nora again' \
  || fail 'and does not crawl nora again' 'no POST /admin/work-items' "$(cat "$work/calls")"
grep -qF 'INSERT INTO "Interactions"' "$work/psql-in" && fail 'and marks nothing again' 'no INSERT' "$(cat "$work/psql-in")" \
  || pass 'and marks nothing again'
called "$psql_call name=nora -v value=/data/originals/nas/nora" && pass "having asked for nora's config at her root" \
  || fail "having asked for nora's config at her root" 'value=/data/originals/nas/nora' "$(cat "$work/calls")"

printf 'config-2 0\n1 10 4\n' > "$work/next-queue"
run
called 'curl POST /admin/work-items' && pass 'a new database, whose config is another, has nora crawled again' \
  || fail 'a new database, whose config is another, has nora crawled again' 'POST /admin/work-items' "$(cat "$work/calls")"
printf 'config-1 4\n' > "$work/next-queue"
run
not_called 'curl POST /admin/work-items' && pass 'and the first one keeps its crawl' \
  || fail 'and the first one keeps its crawl' 'no POST /admin/work-items' "$(cat "$work/calls")"

: > "$work/findmnt-out"
run reload
assert_eq 'a reload with the share dropped succeeds' 0 "$status"
assert_out 'and says it leaves nora alone' "nora's library is left as it is: $share is not a mount point"
[ ! -e "$work/psql-in" ] && pass 'and reads nothing of hers' || fail 'and reads nothing of hers' 'no psql' "$(cat "$work/psql-in")"

echo 'nfs4 rw,soft,timeo=50' > "$work/findmnt-out"
rm "$share/.anichron-seeded"
chmod 000 "$share"
run reload
chmod 755 "$share"
assert_eq 'a reload while the soft share does not answer succeeds' 0 "$status"
assert_out 'and says it leaves nora alone' "nora's library is left as it is: $share does not answer"
assert_no_path 'and copies nothing to it' "$share/.anichron-seeded"
chmod 000 "$share"
nas_fails 'nas on a share that does not answer fails' 'nfs4 rw,soft,timeo=50' "$share does not answer"
chmod 755 "$share"
touch "$share/.anichron-seeded"

echo 'nfs4 rw,soft,timeo=50' > "$work/findmnt-out"
assets='[{"id":"1","path":"2024/a.jpg","deleted":false,"liked":true,"starred":false,"hidden":false},
{"id":"2","path":"2024/b.jpg","deleted":false,"liked":false,"starred":true,"hidden":false},
{"id":"3","path":"2024/c.jpg","deleted":true,"liked":false,"starred":false,"hidden":true},
{"id":"4","path":"2024/d.jpg","deleted":false,"liked":false,"starred":false,"hidden":true},
{"id":"5","path":"2024/e.jpg","deleted":false,"liked":false,"starred":false,"hidden":false}]'
echo "1 $(jq -c . <<<"$assets")" > "$work/psql-out"
cat > "$work/finished-out" <<'JSON'
{"items":[{"kind":"BurstDetection","storageConfigId":"e"},{"kind":"Crawl","storageConfigId":"c","status":"Failed"},
{"kind":"Crawl","storageConfigId":"e","status":"Succeeded","finishedAt":"2026-12-24T10:00:00Z","resultIsPartial":false,"error":null,
"result":{"found":5,"ingested":1,"failed":0,"reconciliation":{"softDeleted":0,"autoRestored":0,"skippedBecause":"IncompleteWalk"}}},
{"kind":"Crawl","storageConfigId":"e","status":"Failed"}],"next":null}
JSON
rm -f "$testbed/.count-nora.json"
run count nora
assert_eq 'count succeeds' 0 "$status"
assert_out "count prints the share's mount first" "testbed: share $share: nfs4 rw,soft,timeo=50"
assert_out 'then the totals' 'nora: 4 active, 1 soft-deleted; 1 liked, 1 starred, 1 hidden'
assert_out 'and that there is nothing to compare with yet' 'no earlier count to compare with'
assert_out "and the latest finished crawl of nora's config" 'latest crawl: Succeeded at 2026-12-24T10:00:00Z'
assert_out 'with what it found' '  found 5, ingested 1, failed 0'
assert_out 'and its reconciliation' '  soft-deleted 0, restored 0, skipped because IncompleteWalk'
assert_lacks 'and no error' 'error:' "$out"
called "$psql_call name=nora" && pass 'count binds the user as a psql variable' \
  || fail 'count binds the user as a psql variable' "$psql_call name=nora" "$(cat "$work/calls")"
assert_eq 'and keeps the count' '5' "$(jq '.assets | length' "$testbed/.count-nora.json")"
called 'curl GET /admin/work-items?group=Finished&pageSize=200' && pass 'reading the work queue as it lists finished items' \
  || fail 'reading the work queue as it lists finished items' 'GET /admin/work-items?group=Finished&pageSize=200' "$(cat "$work/calls")"

assets='[{"id":"1","path":"2024/a.jpg","deleted":true,"liked":true,"starred":false,"hidden":false},
{"id":"2","path":"2025/b.jpg","deleted":false,"liked":false,"starred":true,"hidden":false},
{"id":"3","path":"2024/c.jpg","deleted":false,"liked":false,"starred":false,"hidden":true},
{"id":"4","path":"2024/d.jpg","deleted":false,"liked":true,"starred":false,"hidden":false},
{"id":"6","path":"2024/f.jpg","deleted":false,"liked":false,"starred":false,"hidden":false}]'
echo "1 $(jq -c . <<<"$assets")" > "$work/psql-out"
before_at="$(jq -r .at "$testbed/.count-nora.json")"
run count nora
assert_out 'count again says what changed since the last' \
  "since the count at $before_at: soft-deleted 1, restored 1, moved 1, new 1, gone 1, interactions changed 1"
expected_changes="soft-deleted:
  1 2024/a.jpg
restored:
  3 2024/c.jpg
moved:
  2 2024/b.jpg -> 2025/b.jpg
new:
  6 2024/f.jpg
gone:
  5 2024/e.jpg
interactions changed:
  4 2024/d.jpg: hidden -> liked"
assert_out 'and lists each change by asset id' "$expected_changes"

echo "1 $(jq -c . <<<"$assets")" > "$work/psql-out"
run count nora
assert_out 'count with nothing changed lists nothing' 'soft-deleted 0, restored 0, moved 0, new 0, gone 0, interactions changed 0'
assert_lacks 'under any heading' 'moved:' "$out"

echo '{"items":[{"kind":"Crawl","storageConfigId":"c"}],"next":"page 2"}' > "$work/finished-out"
echo '{"items":[{"kind":"Crawl","storageConfigId":"e","status":"Cancelled","finishedAt":"2026-12-24T11:00:00Z","resultIsPartial":true,"error":"cancelled","result":null}],"next":null}' > "$work/finished-out-2"
run count nora
called 'curl GET /admin/work-items?group=Finished&pageSize=200&after=page%202' && pass 'count reads the next page while none is hers' \
  || fail 'count reads the next page while none is hers' 'after=page%202' "$(cat "$work/calls")"
assert_out 'and finds it there' 'latest crawl: Cancelled at 2026-12-24T11:00:00Z (partial)'
assert_out 'with its error' '  error: cancelled'
assert_out 'and a crawl without a result shows zeros' '  soft-deleted 0, restored 0, skipped because nothing'
echo '{"items":[],"next":null}' > "$work/finished-out"
run count nora
assert_ran 'count with no finished crawl succeeds' 0 'latest crawl: none finished in the work queue' "$status" "$out"
touch "$work/no-login"
run count nora
assert_ran 'count without the work queue succeeds' 0 'latest crawl: the work queue cannot be read' "$status" "$out"
rm "$work/no-login"
: > "$work/findmnt-out"
run count nora
assert_ran 'count with the share dropped succeeds' 0 "testbed: share $share: not mounted" "$status" "$out"
echo 'nfs4 rw,soft,timeo=50' > "$work/findmnt-out"

run count mira
assert_eq 'count of a user off the NAS succeeds' 0 "$status"
assert_lacks 'and shows no share' 'share' "$out"
jq -nc '[range(3000) | {id: "asset-\(.)", path: "2024/a folder with a long name/still number \(.).jpg",
  deleted: false, liked: false, starred: false, hidden: false}]' | sed 's/^/1 /' > "$work/psql-out"
rm -f "$testbed/.count-nora.json"
run count nora
run count nora
assert_eq 'count of a library larger than one argument may hold succeeds' 0 "$status"
assert_out 'and counts it whole' 'nora: 3000 active, 0 soft-deleted'
assert_out 'and compares it with the last count' 'soft-deleted 0, restored 0, moved 0, new 0, gone 0, interactions changed 0'
assert_eq 'and keeps it whole' 3000 "$(jq '.assets | length' "$testbed/.count-nora.json")"

echo '0 []' > "$work/psql-out"
run count nobody
assert_ran 'count of an unknown user fails' 1 'no user nobody' "$status" "$out"
for name in ../nora 'no ra' ''; do
  run count "$name"
  assert_eq "count of '$name' is a usage error" 2 "$status"
done
[ ! -e "$testbed/.count-.json" ] && pass 'and keeps no file for it' || fail 'and keeps no file for it' 'no file' 'one'

run stage-video mira
assert_ran 'stage-video for a user off the NAS fails' 1 "mira's storage root /data/originals/mira is not on the NAS" "$status" "$out"
echo 'nfs4 rw,hard' > "$work/findmnt-out"
run stage-video nora
assert_ran 'stage-video on a hard mount fails' 1 "$share is mounted hard" "$status" "$out"
echo 'nfs4 rw,soft,timeo=50' > "$work/findmnt-out"
run stage-video nora
assert_eq 'stage-video succeeds' 0 "$status"
called "-v $share:/share anichron-media python /tools/testbed.py stage-video /share" \
  && pass "and has the generator write into nora's share" \
  || fail "and has the generator write into nora's share" "-v $share:/share ... stage-video /share" "$(cat "$work/calls")"
not_called "-v $testbed:/testbed anichron-media python /tools/testbed.py stage-video" && pass 'never into the testbed' \
  || fail 'never into the testbed' 'no testbed mount' "$(cat "$work/calls")"

touch "$testbed/.count-nora.json" "$testbed/.crawled"
echo '5 3' > "$work/psql-out"
echo config-1 > "$testbed/.nora-crawled"
run reset
assert_eq 'reset succeeds' 0 "$status"
assert_no_path 'and drops the counts, whose ids the wiped database no longer has' "$testbed/.count-nora.json"
assert_no_path "and mira's old crawls" "$testbed/.crawled"
assert_eq "and nora's old crawl, recording the new one" 5 "$(cat "$testbed/.nora-crawled")"

cp "$work/env-before" "$testbed/.env"
run stage-video nora
assert_ran 'stage-video without NAS_DIR fails' 1 'no NAS share yet: run scripts/testbed.sh nas <dir>' "$status" "$out"
rm -f "$work/findmnt-out" "$work/finished-out" "$work/finished-out-2"

echo "names"

run cases
assert_eq "cases prints the generator's case ids" '["undated", "scenario-move"]' "$out"
called 'build --quiet --target names' && not_called "--tag anichron-media $work" \
  && pass 'cases builds only the bare stage' || fail 'cases builds only the bare stage' '--target names' "$(cat "$work/calls")"

echo "links"

mkdir -p "$testbed/mira"
touch "$testbed/.env"
cat > "$testbed/CHECKLIST.md" <<'LIST'
- Odd shapes, once a month: `/day/2026-01-15`.

### Burst

`burst` · `/day/2026-08-02` · memories of 2022

- [ ] One stack of `5`.
- [ ] Its cover is sharp.

### Live burst

`burst-live` · `/day/2026-08-14` · memories of 2022

- [ ] Looks like `burst` · `/day/2026-01-01`.

### Leap days

`leap-days` · `/day/2026-02-28` · `/day/2028-02-29` · memories of 2024

- [ ] Both years.

## Pages

- [ ] No case's line.

### Undated

`undated` · `/undated`

- [ ] No date.

### Bare

`bare` · `/day/2026-03-01`
LIST
printf '#!/usr/bin/env bash\necho "QR of ${*: -1}"\n' > "$work/bin/qrencode"
chmod +x "$work/bin/qrencode"
run links burst
assert_eq "links prints a case's link, what it shows and its QR code" \
  "0 $(printf '  burst  https://testbed.example/day/2026-08-02\n    One stack of `5`.\n    Its cover is sharp.\nQR of https://testbed.example/day/2026-08-02')" "$status $out"
assert_contains_file "links serves the running API's port" 'http://127.0.0.1:8123' "$work/tailscale-calls"
run links burst-live undated
assert_eq "links prints several cases' links without a QR code" \
  "$(printf '  burst-live  https://testbed.example/day/2026-08-14\n    Looks like `burst` · `/day/2026-01-01`.\n  undated  https://testbed.example/undated\n    No date.')" "$out"
run links leap-days
assert_eq "links prints each of a case's links" \
  "$(printf '  leap-days  https://testbed.example/day/2026-02-28\n  leap-days  https://testbed.example/day/2028-02-29\n    Both years.')" "$out"
rm "$work/bin/qrencode"
run links undated
assert_eq 'links prints no QR code without qrencode' \
  "$(printf '  undated  https://testbed.example/undated\n    No date.')" "$out"
run links nope
assert_ran 'links fails on a case the checklist does not hold' 1 'nope has no link in testbed/CHECKLIST.md' "$status" "$out"
run links bare
assert_ran 'links fails on a case the checklist says nothing of' 1 "testbed/CHECKLIST.md doesn't say what bare shows" "$status" "$out"
touch "$work/no-api"
run links burst
assert_ran 'links with no API running fails' 1 "the API isn't running: run scripts/testbed.sh first" "$status" "$out"
rm "$work/no-api"
run links
assert_ran 'links without a case is a usage error' 2 'usage: scripts/testbed.sh links <case>...' "$status" "$out"

echo "arities"

run arities
assert_eq 'arities lists every command a step may run, with its arguments, a scenario none' \
  '{"fast":0,"normal":0,"crawl":0,"unlock":0,"scratch":0,"scratch-user":0,"scratch-folder":0,"scratch-folders":0,"passphrases":0,"hide":2,"unhide":1,"unsee":1,"unvisit":1,"default-settings":1,"failed-run":0,"new-version":0,"outage":1,"outage-end":0,"count":1,"stage-video":1,"move":0,"restore":0}' "$out"
run arities hide unlock restore
assert_eq 'arities gives each named command its arguments' '{"hide":2,"unlock":0,"restore":0}' "$out"
for command in logs baseline nas; do
  run arities unlock "$command"
  assert_eq "$command, which a step may not run, fails arities" "2 not a command a step may run: $command" "$status $out"
done
jq -n '[range(20000) | "scenario-\(.)"]' > "$work/scenarios-out"
trap '' PIPE
run arities fast
trap - PIPE
assert_eq 'a name found early in a list longer than a pipe holds prints only the arities' '0 {"fast":0}' "$status $out"
rm "$work/scenarios-out"
run unlock now
assert_eq 'a command with more arguments than its arity is a usage error' 2 "$status"
run hide mira
assert_ran 'a command with fewer arguments than its arity is a usage error' 2 'usage: scripts/testbed.sh hide <user> <count>' "$status" "$out"

echo "check"

# check: runs the check on two images, its folder made in $work/tmp; queues the database's answers: the mark that
# before_state makes, per scenario, and mira's assets for the snapshots.
check() {
  rm -rf "$work/judged" "$work/check-env" "$work/crawls" "$work/tmp"
  mkdir "$work/tmp"
  : > "$work/psql-queue"
  echo '1 [{"id":"m1"}]' > "$work/psql-out"
  TMPDIR="$work/tmp" run check api:x worker:x
}
judged() { jq -c "$3" "$work/judged/$1/$2.json"; }

kept="$(find "$testbed" -type f -exec shasum {} + | sort)"
check
assert_ran 'a check whose scenarios left what they declare passes' 0 'all 2 scenarios left what they declare' "$status" "$out"
mapfile -t check_env < "$work/check-env"
assert_contains 'it is a compose project of its own' 'anichron-testbed-check-' "${check_env[0]}"
assert_contains 'on a folder of its own' "$work/tmp/testbed-check." "${check_env[1]}"
assert_eq 'on the given images, a free port and an API folder the containers may read' 'api:x 0 worker:x 755' "$(cat "$work/up-env") ${check_env[2]} ${check_env[3]}"
assert_eq 'its Worker looks for work every second' 'Worker__WorkPollIntervalSeconds=1' "${check_env[4]}"
called 'testbed.py generate --scenarios' && pass "it makes only the scenarios' files" || fail "it makes only the scenarios' files" 'generate --scenarios' "$(cat "$work/calls")"
before 'testbed.py prepare move' 'testbed.py scenario move' && before 'testbed.py scenario move' 'testbed.py judge move' \
  && before 'testbed.py judge move' 'testbed.py scenario swap' \
  && pass 'each scenario runs as its command does, and is judged before the next' \
  || fail 'each scenario runs as its command does, and is judged before the next' 'prepare, scenario, judge' "$(cat "$work/calls")"
assert_eq 'the first snapshot comes after the first crawl' 1 "$(judged swap first .crawl.ingested)"
assert_eq "a scenario is compared with its crawl and the one before" '1 2' "$(judged move before .crawl.ingested) $(judged move now .crawl.ingested)"
assert_eq 'one that takes two crawls with its second and its first' '3 4' "$(judged swap before .crawl.ingested) $(judged swap now .crawl.ingested)"
assert_eq "a snapshot holds the database's assets, each list whole, and nothing unserved" \
  '[["m1"],["m1"],["h1","h2"],["r1"],[]]' "$(judged move now '[(.assets, .day, .hidden, .removed | map(.id)), .unserved]')"
called 'GET /flashbacks/on-this-day?date=2026-09-26' && pass "it opens each scenario's day" || fail "it opens each scenario's day" 'the day 2026-09-26' "$(cat "$work/calls")"
# cleaned <label>: the last check removed its containers, volumes and folder.
cleaned() {
  called 'down --volumes --remove-orphans' && pass "$1 removes its containers and volumes" \
    || fail "$1 removes its containers and volumes" 'down --volumes' "$(cat "$work/calls")"
  assert_eq "$1 removes its folder" '' "$(ls -A "$work/tmp")"
}
cleaned 'a check that passes'
assert_eq 'it leaves testbed/ as it was' "$kept" "$(find "$testbed" -type f -exec shasum {} + | sort)"
assert_no_path 'and serves nothing over Tailscale' "$work/tailscale-calls"
not_called 'logs --no-color' && pass 'and prints no log' || fail 'and prints no log' 'no logs' "$(cat "$work/calls")"

echo h2 > "$work/unserved"
check
assert_eq 'a thumbnail the API does not serve is in the snapshot' '["proxies/h2/thumbnail?v=1"]' "$(judged move now .unserved)"
rm "$work/unserved"

printf 'move: one\nmove: two\n' > "$work/judge-move"
check
assert_ran 'a difference fails the check, under its scenario'"'"'s name' 1 $'declare:\nmove: one\nmove: two' "$status" "$out"
called 'testbed.py judge swap' && pass 'and the next scenarios still run' || fail 'and the next scenarios still run' 'judge swap' "$(cat "$work/calls")"
called 'logs --no-color' && pass "and prints the stack's log" || fail "and prints the stack's log" 'logs' "$(cat "$work/calls")"
cleaned 'a check with a difference'
rm "$work/judge-move"

echo move > "$work/judge-breaks"
check
assert_ran 'a comparison that fails is no pass' 1 'cannot compare what move left' "$status" "$out"
rm "$work/judge-breaks"

echo 'move: one' > "$work/judge-move"
echo swap > "$work/judge-breaks"
check
assert_ran 'a step that fails later still shows the differences before it' 1 'move: one' "$status" "$out"
assert_contains 'and what failed' 'cannot compare what swap left' "$out"
rm "$work/judge-move" "$work/judge-breaks"

touch "$work/judge-signals"
check
assert_eq 'a second signal while it cleans up does not stop that' 130 "$status"
cleaned 'a check stopped by two signals'
rm "$work/judge-signals"

touch "$work/crawl-fails"
check
assert_ran 'a crawl that fails ends the check' 1 'crawl w Failed' "$status" "$out"
not_called 'testbed.py scenario' && pass 'before any scenario' || fail 'before any scenario' 'no scenario' "$(cat "$work/calls")"
cleaned 'a check whose crawl fails'
rm "$work/crawl-fails"

touch "$work/up-fails"
check
assert_ran 'containers that do not start fail the check' 1 'the containers did not start' "$status" "$out"
cleaned 'a check that did not start'
rm "$work/up-fails"

run check api:x
assert_ran 'a check without its Worker image is a usage error' 2 'usage: scripts/testbed.sh check <api-image> <worker-image>' "$status" "$out"
run --help
assert_contains '--help describes the check' 'check <api-image> <worker-image>' "${out#*<scenario>}"

finish_tests
