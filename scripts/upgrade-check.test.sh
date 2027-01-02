#!/usr/bin/env bash
# Tests for upgrade-check.sh. Run: scripts/verify.sh script-tests scripts/upgrade-check.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
work=$(cd "$(mktemp -d "${TMPDIR:-/tmp}/upgrade-check-test.XXXXXXXX")" && pwd)
trap 'rm -rf "$work"' EXIT

bin="$work/bin"
state="$work/state"
mkdir -p "$bin"

cat >"$bin/docker" <<'EOF'
#!/usr/bin/env bash
project=${COMPOSE_PROJECT_NAME:-}
echo "docker $* [api=${E2E_API_IMAGE:-} worker=${E2E_WORKER_IMAGE:-} photo=$(cat "${E2E_LIBRARY:-}/photo.jpg" 2>&1) project=$project]" >>"$FAKE_STATE/calls"
case "$1" in
  pull) [ ! -e "$FAKE_STATE/pull-fails" ] || exit 1; exit 0 ;;
  build) exit 0 ;;
  image)
    [ "$2" = inspect ] || exit 9
    [ ! -e "$FAKE_STATE/inspect-fails" ] || exit 1
    cat "$FAKE_STATE/worker-user"; exit 0 ;;
  container)
    case "$2 ${!#}" in
      'inspect db-container') [ -e "$FAKE_STATE/db-on-tmpfs" ] || echo anichron-upgrade_postgres_data ;;
      'inspect db-recreated')
        if [ -e "$FAKE_STATE/db-moved" ]; then echo anichron-e2e_postgres_data
        elif [ ! -e "$FAKE_STATE/db-recreated-on-tmpfs" ]; then echo anichron-upgrade_postgres_data
        fi ;;
      *) exit 9 ;;
    esac
    exit 0 ;;
  volume)
    [ "$2" = ls ] || exit 9
    [ ! -e "$FAKE_STATE/volume-ls-fails" ] || exit 1
    for volume in "$FAKE_STATE"/volume-*; do [ ! -e "$volume" ] || echo "${volume##*/volume-}"; done
    exit 0 ;;
  compose) ;;
  *) exit 9 ;;
esac
previous=''
for arg in "$@"; do
  [ "$previous" != -f ] || [ "${arg##*/}" != database.yml ] || cp "$arg" "$FAKE_STATE/database.yml"
  previous=$arg
done
volume="$FAKE_STATE/volume-${project}_postgres_data"
old=true
[ "${E2E_API_IMAGE:-}" != new-api ] || old=false
restored="$FAKE_STATE/restored-$project"
case " $* " in
  *' config --format json '*)
    [ ! -e "$FAKE_STATE/config-fails" ] || exit 1
    sed "s|\${DOCKERHUB_USERNAME}|$DOCKERHUB_USERNAME|g;s|\${ANICHRON_VERSION}|$ANICHRON_VERSION|g" "$5" | yq -o json 'explode(.)' ;;
  *' logs '*anichron-migrate*)
    [ ! -e "$restored" ] || [ ! -e "$FAKE_STATE/restore-logs-fail" ] || exit 1
    printf 'info: Migrate[0]\n      Starting.\n'
    if [ -e "$FAKE_STATE/refused" ]; then
      [ ! -e "$FAKE_STATE/logs-fail" ] || exit 1
      cat "$FAKE_STATE/refusal-log"
    elif [ ! -e "$restored" ] || [ -e "$FAKE_STATE/restore-seeds" ]; then
      echo "      Temporary password for admin 'admin': calm-river-stone (change it)"
    fi ;;
  *' logs '*' anichron-api '*|*' logs '*' anichron-worker '*)
    [ ! -e "$FAKE_STATE/unread" ] || exit 1
    echo 'info: Host[0]'
    stack=new
    ! $old || stack=release
    [ ! -e "$restored" ] || stack=$stack-restored
    [ ! -e "$FAKE_STATE/rolled-back" ] || [ -e "$restored" ] || stack=$stack-again
    [ ! -e "$FAKE_STATE/errs-$stack" ] || printf 'fail: Mira.Scheduler[0]\n      Scheduling failed.\n' ;;
  *' logs '*) echo 'the stack log' ;;
  *' ps -q anichron-db '*)
    if ! $old && [ -e "$FAKE_STATE/db-recreated" ]; then echo db-recreated; else echo db-container; fi ;;
  *' ps '*)
    echo anichron-db
    [ -e "$FAKE_STATE/refused" ] && [ ! -e "$FAKE_STATE/refusal-starts" ] || printf 'anichron-api\nanichron-worker\n' ;;
  *' exec '*pg_dump*) echo 'the dump' ;;
  *' exec '*pg_restore*)
    [ ! -e "$FAKE_STATE/restore-fails" ] || { echo 'pg_restore: error: could not execute query' >&2; exit 1; }
    cat >"$FAKE_STATE/loaded-$project"
    touch "$restored" ;;
  *' exec '*psql*)
    if [ -e "$FAKE_STATE/ran" ]; then cat "$FAKE_STATE/history-after"; else cat "$FAKE_STATE/history"; fi
    [ ! -e "$FAKE_STATE/refused" ] || [ ! -e "$FAKE_STATE/refusal-writes" ] || echo 0_Downgraded ;;
  *' run '*anichron-migrate*)
    touch "$FAKE_STATE/ran"
    cat "$FAKE_STATE/migrate-log"
    status=$(cat "$FAKE_STATE/migrate-status")
    [ "$status" != 0 ] || touch "$FAKE_STATE/migrated"
    exit "$status" ;;
  *' down '*)
    case " $* " in *' -v '*|*' --volumes '*) rm -f "$volume" ;; esac ;;
  *' up '*anichron-db' ') touch "$volume" ;;
  *' up '*)
    touch "$volume"
    rm -f "$FAKE_STATE/refused"
    if ! $old; then
      [ ! -e "$FAKE_STATE/migrated" ] || [ ! -e "$FAKE_STATE/up-fails" ] || exit 1
    elif [ -e "$FAKE_STATE/migrated" ] && [ ! -e "$restored" ] && [ ! -e "$FAKE_STATE/old-accepts" ]; then
      touch "$FAKE_STATE/refused" "$FAKE_STATE/rolled-back"
      exit 1
    fi ;;
esac
exit 0
EOF

cat >"$bin/gh" <<'EOF'
#!/usr/bin/env bash
echo "gh $*" >>"$FAKE_STATE/calls"
[ "$1 $2" = 'release list' ] || exit 9
[ ! -e "$FAKE_STATE/gh-fails" ] || exit 1
case " $* " in
  *' --exclude-drafts '*) jq '[.[] | select(.isDraft | not)]' "$FAKE_STATE/releases" ;;
  *) cat "$FAKE_STATE/releases" ;;
esac
EOF

cat >"$bin/pnpm" <<'EOF'
#!/usr/bin/env bash
echo "pnpm $* [base=${UPGRADE_BASE_URL:-} admin=${UPGRADE_ADMIN_PASSWORD:-} project=${COMPOSE_PROJECT_NAME:-}]" >>"$FAKE_STATE/calls"
case "$*" in
  *' install '*) ;;
  *' upgrade-seed')
    [ ! -e "$FAKE_STATE/seed-fails" ] || { echo 'the seed timed out'; exit 1; }
    echo '{"users":[]}' >"$UPGRADE_MANIFEST" ;;
  *' upgrade-read-back')
    case "$2" in
      */upgrade-check-from.*) [ ! -e "$FAKE_STATE/release-read-back-fails" ] || { echo 'a like is gone'; exit 1; } ;;
    esac
    cat "$FAKE_STATE/read-back-out"
    exit "$(cat "$FAKE_STATE/read-back-status")" ;;
  *) exit 9 ;;
esac
EOF
chmod +x "$bin"/*

# The repository: a release v1.0.0-alpha.1 with migration 1_First and a seed,
# then master adding 2_Second.
repo="$work/repo"
migration() {
  printf '[Migration("%s")]\npartial class M;\n' "$1" >"$repo/src/Anichron.Core/Migrations/$1.Designer.cs"
  printf 'Up: %s\n' "$1" >"$repo/src/Anichron.Core/Migrations/$1.cs"
}
git init -q "$repo"
git -C "$repo" lfs install --local --skip-repo >/dev/null
library=src/Anichron.UI/e2e/media/mira
mkdir -p "$repo/scripts" "$repo/src/Anichron.Core/Migrations" "$repo/$library" "$repo/docs" "$repo/.github/workflows"
echo '*.jpg filter=lfs diff=lfs merge=lfs -text' >"$repo/.gitattributes"
echo "the release's photo" >"$repo/$library/photo.jpg"
cp "$here/upgrade-check.sh" "$here/migrate-passphrase.sh" "$here/published-images.sh" "$here/release-version.sh" "$here/doc-commands.sh" \
  "$here/stack-errors.sh" "$here/stack-errors.json" "$repo/scripts/"
cp "$here/../docs/self-hosting.md" "$repo/docs/"
yq '.services["anichron-api"].image = "${DOCKERHUB_USERNAME}/mira-api:${ANICHRON_VERSION}"
  | .services["anichron-worker"].image = "${DOCKERHUB_USERNAME}/mira-worker:${ANICHRON_VERSION}"' \
  "$here/../src/docker-compose.yml" >"$repo/src/docker-compose.yml"
echo 'services: {}' >"$repo/src/docker-compose.e2e.yml"
cat >"$repo/.github/workflows/ci.yml" <<'YAML'
jobs:
  docker-publish:
    strategy:
      matrix:
        include:
          - { repo: mira-api, dockerfile: src/Mira.Api/Dockerfile }
          - { repo: mira-worker, dockerfile: src/Mira.Worker/Dockerfile }
YAML
echo '{"scripts":{"upgrade-seed":"playwright test","upgrade-read-back":"playwright test"}}' >"$repo/src/Anichron.UI/package.json"
migration 1_First
git -C "$repo" add -A
git_as_mira -C "$repo" commit -q -m release
git -C "$repo" tag v1.0.0-alpha.1
git -C "$repo" rm -q src/Anichron.UI/package.json
git_as_mira -C "$repo" commit -q -m 'no seed'
git -C "$repo" tag v0.9.0-alpha.1
git -C "$repo" reset -q --hard v1.0.0-alpha.1
migration 2_Second
echo "the checkout's photo" >"$repo/$library/photo.jpg"
git -C "$repo" add -A
git_as_mira -C "$repo" commit -q -m 'second migration'

# refuse <text>: what the release's anichron-migrate logs when it refuses the upgraded database.
refuse() { printf 'fail: Anichron.API.Infrastructure.DatabaseStartupExtensions[0]\n      %s\n' "$1" >"$state/refusal-log"; }

# reset: a release list with a draft newer than v1.0.0-alpha.1, a database
# holding 1_First, and a migrate and read-back that pass.
reset() {
  rm -rf "$state" "$work/out" "$work/summary" "$work/tmp"
  mkdir -p "$state" "$work/tmp"
  echo '[{"tagName":"v1.1.0","isDraft":true},{"tagName":"v1.0.0-alpha.1","isDraft":false},{"tagName":"v0.9.0","isDraft":false}]' >"$state/releases"
  echo 1_First >"$state/history"
  printf '1_First\n2_Second\n' >"$state/history-after"
  printf 'info: Migrate[0]\n      Applying migration 2_Second\n' >"$state/migrate-log"
  echo 0 >"$state/migrate-status"
  refuse 'The database holds migrations this version of Anichron does not know: 2_Second.'
  echo '  1 passed' >"$state/read-back-out"
  echo 0 >"$state/read-back-status"
  echo >"$state/worker-user"
  git -C "$repo" checkout -q -- .
}

check() {
  (cd "$repo" && FAKE_STATE="$state" PATH="$bin:$PATH" DOCKERHUB_USERNAME=mira \
    GITHUB_STEP_SUMMARY="$work/summary" TMPDIR="$work/tmp" E2E_API_IMAGE=caller-api E2E_WORKER_IMAGE=caller-worker \
    scripts/upgrade-check.sh --out "$work/out" "$@" new-api new-worker)
}

summary() { cat "$work/summary" 2>/dev/null; }
calls() { cat "$state/calls" 2>/dev/null; }

echo 'the previous release'

reset
echo '[{"tagName":"v1.1.0","isDraft":true}]' >"$state/releases"
out=$(check 2>&1); status=$?
assert_ran 'no published release is not a pass' 2 'gh listed no published release' "$status" "$out"
assert_lacks 'no published release starts nothing' 'compose' "$(calls)"

reset
out=$(check 2>&1); status=$?
assert_ran 'an upgrade that keeps everything passes' 0 '' "$status" "$out"
assert_contains 'the newest published release is the previous version, a draft skipped' \
  'docker pull --quiet mira/mira-api:1.0.0-alpha.1' "$(calls)"
assert_contains "the release's worker image is the one its own compose file names" 'docker pull --quiet mira/mira-worker:1.0.0-alpha.1' "$(calls)"
assert_contains 'the summary names the previous version' 'v1.0.0-alpha.1' "$(summary)"
assert_contains 'the summary lists the added ids' "- \`2_Second\`" "$(summary)"
assert_lacks "a pass leaves migrate's log out of the summary" 'Applying migration' "$(summary)"
assert_file 'the manifest is kept in --out' "$work/out/manifest.json"
assert_contains_file "migrate's log is kept in --out" 'Applying migration 2_Second' "$work/out/migrate.log"
assert_lacks "the history is read as the database's own user" 'psql -U anichron' "$(calls)"
assert_contains_file 'the stack log is kept in --out' 'the stack log' "$work/out/stack.log"
assert_eq "the release's worktree is removed" 1 "$(git -C "$repo" worktree list | wc -l | tr -d ' ')"

# The stack's steps, one per line, with the API image and the project each ran with.
steps() {
  calls | sed -n \
    -e 's/^docker compose .* up -d --wait anichron-db \[api=\(.*\) worker=.* project=\(.*\)\]$/start the database \1 \2/p' \
    -e 's/^docker compose .* up -d \[api=\(.*\) worker=.* project=\(.*\)\]$/start \1 \2/p' \
    -e 's/^docker compose .* up --detach .*\[api=\(.*\) worker=.* project=\(.*\)\]$/up \1 \2/p' \
    -e 's/^docker compose .* run .*anichron-migrate.*\[api=\(.*\) worker=.* project=\(.*\)\]$/migrate \1 \2/p' \
    -e 's/^docker compose .* run .*--entrypoint sh anichron-worker -c chown -R "${WORKER_RUN_AS:-$APP_UID:$APP_UID}" \/data\/proxies \[api=\(.*\) worker=.* project=\(.*\)\]$/own the proxies \1 \2/p' \
    -e 's/^docker compose .* exec -T anichron-db sh -c pg_dump.*\[api=.* project=\(.*\)\]$/dump \1/p' \
    -e 's/^docker compose .* exec -T anichron-db sh -c pg_restore.*\[api=.* project=\(.*\)\]$/load \1/p' \
    -e 's/^docker compose .* stop anichron-api anichron-worker.*$/stop/p' \
    -e 's/^docker compose .* down \(.*\) \[api=.* project=\(.*\)\]$/down \1 \2/p' \
    -e 's/^docker compose .* down \[api=.* project=\(.*\)\]$/down \1/p' \
    -e 's/^pnpm .* upgrade-seed \[base=\(.*\) admin=\(.*\) project=.*\]$/seed \1 \2/p' \
    -e "s|^pnpm --dir $repo/.* upgrade-read-back \\[.* project=\\(.*\\)\\]\$|read-back \\1|p" \
    -e "s|^pnpm --dir $work/tmp/.* upgrade-read-back \\[.* project=\\(.*\\)\\]\$|release read-back \\1|p"
}
old_api=mira/mira-api:1.0.0-alpha.1
assert_eq "the release is seeded and backed up, upgraded and read back, refused, restored for the release and restored anew" \
  "down --volumes --remove-orphans anichron-upgrade
down --volumes --remove-orphans anichron-upgrade-restored
up $old_api anichron-upgrade
seed https://localhost:8444 calm-river-stone
dump anichron-upgrade
stop
migrate new-api anichron-upgrade
own the proxies new-api anichron-upgrade
up new-api anichron-upgrade
read-back anichron-upgrade
stop
start $old_api anichron-upgrade
start new-api anichron-upgrade
up new-api anichron-upgrade
stop
down -v anichron-upgrade
start the database $old_api anichron-upgrade
load anichron-upgrade
start $old_api anichron-upgrade
up $old_api anichron-upgrade
release read-back anichron-upgrade
stop
down anichron-upgrade
start the database new-api anichron-upgrade-restored
load anichron-upgrade-restored
start new-api anichron-upgrade-restored
up new-api anichron-upgrade-restored
read-back anichron-upgrade-restored
stop
down --volumes --remove-orphans anichron-upgrade
down --volumes --remove-orphans anichron-upgrade-restored" "$(steps)"
assert_contains_file 'the dump is kept in --out' 'the dump' "$work/out/anichron.dump"
assert_eq "the new project loads the dump" 'the dump' "$(cat "$state/loaded-anichron-upgrade-restored")"
assert_contains "the summary says the release refused the upgraded database" 'refused' "$(summary)"
assert_contains "the release's own seed runs, from its checkout" "pnpm --dir $work/tmp/" \
  "$(calls | grep upgrade-seed)"
assert_contains "the checkout's read-back runs" "pnpm --dir $repo/src/Anichron.UI upgrade-read-back" "$(calls)"
compose_calls() { calls | grep '^docker compose '; }
assert_eq "the release's images run only on the release's own E2E stack" '' \
  "$(compose_calls | grep "api=$old_api " | grep -v -- "-f $work/tmp/upgrade-check-from\.[^/]*/previous/src/docker-compose.e2e.yml ")"
assert_eq "the new images run only on the checkout's E2E stack" '' \
  "$(compose_calls | grep 'api=new-api ' | grep -v -- "-f $repo/src/docker-compose.e2e.yml ")"
assert_eq "every stack mounts the release's library, its LFS files in place" '' \
  "$(compose_calls | grep -v -- "photo=the release's photo ")"
assert_eq "every compose call but a log's or the release's config, the doc's included, keeps the database in a volume" '' \
  "$(compose_calls | grep -v ' logs ' | grep -v ' config ' | grep -v -- "\.yml -f $work/tmp/upgrade-check-from\.[^/]*/database\.yml ")"
assert_eq "the database's volume is the one src/docker-compose.yml gives it" \
  "$(yq '.services["anichron-db"].volumes, .volumes' "$repo/src/docker-compose.yml")" \
  "$(yq '.services["anichron-db"].volumes, .volumes' "$state/database.yml")"
assert_eq "the database leaves the E2E stack's tmpfs" '!reset 0' \
  "$(yq '.services["anichron-db"].tmpfs | tag + " " + (length | tostring)' "$state/database.yml")"
assert_contains "the release's Worker image says who owned the proxies" \
  'docker image inspect --format {{.Config.User}} mira/mira-worker:1.0.0-alpha.1' "$(calls)"

echo 'the checks'

reset
echo '[{"tagName":"v0.9.0-alpha.1","isDraft":false}]' >"$state/releases"
out=$(check 2>&1); status=$?
assert_ran 'a release whose tag has no seed fails' 1 'v0.9.0-alpha.1 has no seed' "$status" "$out"
assert_contains 'the summary says the tag has no seed' 'has no seed' "$(summary)"
assert_lacks 'a release with no seed starts nothing' 'compose' "$(calls)"

reset
echo 'The migration 2_Second failed: column "x" does not exist' >"$state/migrate-log"
echo 3 >"$state/migrate-status"
out=$(check 2>&1); status=$?
assert_ran 'a migrate that exits non-zero fails' 1 'anichron-migrate exited 3' "$status" "$out"
assert_contains "the summary holds migrate's log" 'column "x" does not exist' "$(summary)"
assert_lacks 'a failed migrate starts no new stack' 'up --detach --wait --quiet-pull [api=new-api' "$(calls)"
assert_lacks 'a failed migrate reads nothing back' 'upgrade-read-back' "$(calls)"
assert_contains 'a failed migrate still tears the stack down' 'down --volumes' "$(calls)"
assert_contains 'a failed migrate lists the ids it added before failing' "- \`2_Second\`" "$(summary)"

reset
printf '0_Renamed\n1_First\n' >"$state/history"
out=$(check 2>&1); status=$?
assert_ran 'a history id this checkout does not know fails, even when migrate passes' 1 '0_Renamed' "$status" "$out"
assert_contains 'the summary names the unknown id' '`0_Renamed` is in the history' "$(summary)"
assert_contains "the summary holds migrate's log on any failure" 'Applying migration 2_Second' "$(summary)"
assert_contains 'the read-back still runs, for one summary of every failure' 'upgrade-read-back' "$(calls)"

reset
echo 'Up: 1_First, edited' >"$repo/src/Anichron.Core/Migrations/1_First.cs"
out=$(check 2>&1); status=$?
assert_ran 'a shipped migration edited since the release fails' 1 '1_First' "$status" "$out"
assert_contains 'the summary names the edited migration' '`1_First` shipped in the release v1.0.0-alpha.1' "$(summary)"
assert_lacks 'an edited migration is not called unknown' 'no such migration' "$(summary)"

reset
rm "$repo/src/Anichron.Core/Migrations/1_First.cs" "$repo/src/Anichron.Core/Migrations/1_First.Designer.cs"
out=$(check 2>&1); status=$?
assert_ran 'a removed migration fails as unknown' 1 '`1_First` is in the history' "$status" "$out"
assert_lacks 'a removed migration is not also called edited' 'has changed since' "$out"

reset
touch "$state/up-fails"
out=$(check 2>&1); status=$?
assert_ran 'a new stack that does not become healthy fails' 1 'did not become healthy' "$status" "$out"
assert_lacks 'an unhealthy stack reads nothing back' 'upgrade-read-back' "$(calls)"
assert_contains 'an unhealthy stack still lists the added ids' "- \`2_Second\`" "$(summary)"

reset
touch "$state/db-recreated"
out=$(check 2>&1); status=$?
assert_ran "a new stack that recreates the release's database on its volume passes" 0 '' "$status" "$out"
assert_contains 'a recreated database is read back' 'upgrade-read-back' "$(calls)"

reset
touch "$state/db-recreated" "$state/db-moved"
out=$(check 2>&1); status=$?
assert_ran "a new stack whose database is in another volume is not a check result" 2 'is not in the volume anichron-upgrade_postgres_data' "$status" "$out"
assert_lacks 'a database in another volume reads nothing back' 'upgrade-read-back' "$(calls)"

reset
touch "$state/db-recreated" "$state/db-recreated-on-tmpfs"
out=$(check 2>&1); status=$?
assert_ran "a new stack whose database is on tmpfs is not a check result" 2 'is not in the volume anichron-upgrade_postgres_data' "$status" "$out"
assert_lacks 'a database on tmpfs reads nothing back' 'upgrade-read-back' "$(calls)"

reset
echo '  1) read-back.ts › each interaction is still on its asset: liked expected true' >"$state/read-back-out"
echo 1 >"$state/read-back-status"
out=$(check 2>&1); status=$?
assert_ran 'a read-back that fails fails the check' 1 'read-back did not find' "$status" "$out"
assert_contains "the summary holds the read-back's failure" 'liked expected true' "$(summary)"
assert_contains 'the summary still lists the added ids' "- \`2_Second\`" "$(summary)"

echo 'the database volume'

reset
cp "$repo/docs/self-hosting.md" "$work/doc"
sed '/<!-- upgrade-check: remove-database -->/,/```$/s/ down -v$/ down/' "$work/doc" >"$repo/docs/self-hosting.md"
out=$(check 2>&1); status=$?
assert_ran "a remove-database that keeps the volume fails" 1 \
  "the doc's \`remove-database\` left the database's volume anichron-upgrade_postgres_data" "$status" "$out"

reset
sed '/<!-- upgrade-check: keep-database -->/,/```$/s/ down$/ down -v/' "$work/doc" >"$repo/docs/self-hosting.md"
out=$(check 2>&1); status=$?
assert_ran "a keep-database that removes the volume fails" 1 \
  "the doc's \`keep-database\` removed the database's volume anichron-upgrade_postgres_data" "$status" "$out"

reset
touch "$state/db-on-tmpfs"
out=$(check 2>&1); status=$?
assert_ran "a release's database in no volume is not a check result" 2 \
  'the database of the release v1.0.0-alpha.1 is in no single volume' "$status" "$out"
assert_lacks 'a database in no volume is not seeded' 'upgrade-seed' "$(calls)"

reset
touch "$state/volume-ls-fails"
assert_exit 'docker failing to list the volumes is not a check failure' 2 'docker could not list the volumes' check

echo "the proxies' owner"

for user in root 0 0:0; do
  reset
  echo "$user" >"$state/worker-user"
  check >/dev/null 2>&1
  assert_contains "a release whose Worker ran as $user gives the proxies to the Worker's user" \
    'own the proxies new-api anichron-upgrade' "$(steps)"
done

reset
echo 1654 >"$state/worker-user"
sed '/<!-- upgrade-check: own-proxies -->/d' "$work/doc" >"$repo/docs/self-hosting.md"
out=$(check 2>&1); status=$?
assert_ran "a release whose Worker ran as 1654 upgrades with the doc's plain Upgrade" 0 '' "$status" "$out"
assert_lacks 'a release whose Worker ran as 1654 leaves the proxies as they are' 'own the proxies' "$(steps)"
assert_eq 'the plain Upgrade starts the new images right after migrate' 'up new-api anichron-upgrade' \
  "$(steps | sed -n '/^migrate new-api anichron-upgrade$/{n;p;}')"

reset
touch "$state/inspect-fails"
assert_exit "docker failing to inspect the release's Worker is not a check failure" 2 \
  'docker could not inspect mira/mira-worker:1.0.0-alpha.1' check

echo 'back up, roll back and restore'

reset
sed '/<!-- upgrade-check: load-dump -->/d' "$work/doc" >"$repo/docs/self-hosting.md"
out=$(check 2>&1); status=$?
assert_ran 'a doc that marks no load-dump fails' 1 'marks no single bash block `upgrade-check: load-dump`' "$status" "$out"
assert_lacks 'a missing command starts no restore' 'pg_restore' "$(calls)"

reset
sed 's/<!-- upgrade-check: dump -->/&\n\n&/' "$work/doc" >"$repo/docs/self-hosting.md"
out=$(check 2>&1); status=$?
assert_ran 'a doc that marks the dump twice fails' 1 'marks no single bash block `upgrade-check: dump`' "$status" "$out"

reset
sed '/<!-- upgrade-check: start-rest -->/{n;s/```bash/```sh/;}' "$work/doc" >"$repo/docs/self-hosting.md"
out=$(check 2>&1); status=$?
assert_ran 'a marker not right above a bash block fails' 1 '`upgrade-check: start-rest`' "$status" "$out"

reset
touch "$state/restore-fails"
out=$(check 2>&1); status=$?
assert_ran "a doc command that fails fails the check" 1 "the doc's \`load-dump\` failed (self-hosting.log)" "$status" "$out"
assert_contains_file "the command's output is kept" 'could not execute query' "$work/out/self-hosting.log"
assert_contains 'the summary holds the commands log' 'could not execute query' "$(summary)"

reset
touch "$state/restore-seeds"
out=$(check 2>&1); status=$?
assert_ran 'a restore into which migrate seeds an admin fails' 1 \
  'anichron-migrate seeded an admin into the database restored for the release v1.0.0-alpha.1' "$status" "$out"
assert_contains 'both restores are checked for an admin' 'restored for the new images' "$out"

reset
touch "$state/restore-logs-fail"
assert_exit 'docker failing to read a restored migrate is not a pass' 2 \
  'could not read the log of anichron-migrate restored for the release v1.0.0-alpha.1' check

reset
touch "$state/old-accepts"
out=$(check 2>&1); status=$?
assert_ran 'a release that starts on the upgraded database fails' 1 \
  'the release v1.0.0-alpha.1 started on the database the new images migrated' "$status" "$out"
assert_lacks 'an accepted database is not called refused' 'refused' "$(summary)"

reset
refuse 'The database is from another version.'
out=$(check 2>&1); status=$?
assert_ran "a refusal that does not name the added id fails" 1 'without naming `2_Second` (roll-back.log)' "$status" "$out"

reset
touch "$state/refusal-starts"
out=$(check 2>&1); status=$?
assert_ran 'a refusal that still starts the API or Worker fails' 1 \
  "the release v1.0.0-alpha.1's API or Worker started although anichron-migrate refused it" "$status" "$out"

reset
touch "$state/logs-fail"
assert_exit 'docker failing to read the refusal is not a check failure' 2 'could not read the log of the refusing anichron-migrate' check

reset
touch "$state/refusal-writes"
out=$(check 2>&1); status=$?
assert_ran 'a refusal that changes the history fails' 1 'rolling back to the release v1.0.0-alpha.1 changed the migration history' "$status" "$out"
assert_contains_file 'the history after the refusal is kept' '0_Downgraded' "$work/out/history-roll-back.txt"

reset
echo 1_First >"$state/history-after"
printf 'info: Migrate[0]\n      No migrations were applied.\n' >"$state/migrate-log"
out=$(check 2>&1); status=$?
assert_ran 'no added migration passes' 0 '' "$status" "$out"
assert_contains 'with no added migration the summary says there was nothing to refuse' 'had nothing to refuse' "$(summary)"
assert_eq 'with no added migration the restores follow the read-back' 'down -v anichron-upgrade' \
  "$(steps | sed -n '/^read-back anichron-upgrade$/{n;n;p;}')"

reset
touch "$state/release-read-back-fails"
out=$(check 2>&1); status=$?
assert_ran "the release's read-back failing on the restore fails" 1 \
  'in the database restored for the release v1.0.0-alpha.1 (read-back-release.log)' "$status" "$out"
assert_contains "the restore for the new images still runs, for one summary" 'read-back anichron-upgrade-restored' "$(steps)"
assert_contains "the summary holds the release's read-back" 'a like is gone' "$(summary)"

reset
jq '.scripts |= del(.["upgrade-read-back"])' "$repo/src/Anichron.UI/package.json" >"$work/package.json"
cp "$work/package.json" "$repo/src/Anichron.UI/package.json"
git_as_mira -C "$repo" commit -qam 'no read-back' && git -C "$repo" tag v1.0.0-alpha.2
echo '[{"tagName":"v1.0.0-alpha.2","isDraft":false}]' >"$state/releases"
out=$(check 2>&1); status=$?
assert_ran 'a release with no read-back fails' 1 'v1.0.0-alpha.2 has no read-back' "$status" "$out"
git -C "$repo" reset -q --hard HEAD~1

echo "the stacks' logs"

while IFS='|' read -r stack whose; do
  reset
  touch "$state/errs-$stack"
  out=$(check 2>&1); status=$?
  assert_ran "an error of $whose fails the check" 1 "$whose logged an unexpected error (errors.log)" "$status" "$out"
  assert_contains 'the summary holds the error, with its service' 'anichron-worker: fail: Mira.Scheduler[0]' "$(summary)"
  assert_contains 'and the check goes on, for one summary' 'read-back anichron-upgrade-restored' "$(steps)"
done <<'STACKS'
release|the release v1.0.0-alpha.1
new|the new stack
new-again|the new stack after the roll back
release-restored|the release v1.0.0-alpha.1, restored,
new-restored|the new images, restored,
STACKS

reset
printf 'fail: Mira.Seeds[0]\n      No interval.\n' >>"$state/migrate-log"
out=$(check 2>&1); status=$?
assert_ran 'an error of a migrate that exits 0 fails the check' 1 'the new anichron-migrate logged an unexpected error' "$status" "$out"

reset
printf 'fail: Mira.Seeds[0]\n      No interval.\n' >>"$state/refusal-log"
out=$(check 2>&1); status=$?
assert_ran 'an error beside the refusal fails the check' 1 'the refusal of the release v1.0.0-alpha.1 logged an unexpected error' "$status" "$out"

reset
touch "$state/unread"
assert_exit 'logs docker cannot read are not a pass' 2 'the logs of the release v1.0.0-alpha.1 could not be judged' check

echo '--from'

reset
out=$(check --from v1.0.0-alpha.1 2>&1); status=$?
assert_ran 'an upgrade from a ref passes' 0 '' "$status" "$out"
assert_lacks 'a ref asks gh for no release' 'gh release' "$(calls)"
assert_lacks 'a ref pulls nothing' 'docker pull' "$(calls)"
assert_contains "a ref's API image is built from its checkout" \
  "/previous/src/Mira.Api/Dockerfile -t upgrade/mira-api:from $work/tmp/" "$(calls)"
assert_contains "a ref's Worker image is built" '/previous/src/Mira.Worker/Dockerfile -t upgrade/mira-worker:from' "$(calls)"
assert_contains "a ref's Worker image says who owned the proxies" \
  'docker image inspect --format {{.Config.User}} upgrade/mira-worker:from' "$(calls)"
assert_contains "a ref's images start the stack, as its own compose file names them" \
  'up --detach --wait --quiet-pull [api=upgrade/mira-api:from worker=upgrade/mira-worker:from photo=' "$(calls)"

reset
yq -i '.jobs."docker-publish".strategy.matrix.include[1].repo = "mira-crawler"' "$repo/.github/workflows/ci.yml"
git_as_mira -C "$repo" commit -q -a -m 'publishes the worker by another name'
out=$(check --from HEAD 2>&1); status=$?
assert_ran 'a compose file naming an image its ref does not publish is not a check failure' 2 \
  'names upgrade/mira-worker:from, which its ci.yml publishes no image for' "$status" "$out"
assert_lacks 'and starts nothing' ' up ' "$(calls)"
git -C "$repo" reset -q --hard HEAD~1

reset
long=$(printf '%060000d' 0) yq -i '.jobs."docker-publish".strategy.matrix.include +=
  ([1, 2, 3, 4] | map({"repo": "mira-" + strenv(long) + ., "dockerfile": "src/Mira.Api/Dockerfile"}))' "$repo/.github/workflows/ci.yml"
git_as_mira -C "$repo" commit -q -a -m 'publishes more image names than a pipe holds'
out=$(trap '' PIPE; check --from HEAD 2>&1); status=$?
assert_ran 'an upgrade from a ref whose image list is longer than a pipe holds passes' 0 '' "$status" "$out"
assert_lacks 'and finding its images early breaks no pipe' 'Broken pipe' "$out"
git -C "$repo" reset -q --hard HEAD~1

reset
assert_exit 'a ref that names no commit is refused' 2 'no commit nowhere' check --from nowhere

echo 'outside the check'

reset
touch "$state/gh-fails"
assert_exit 'gh failing is not a check failure' 2 'could not list the releases' check

reset
touch "$state/seed-fails"
out=$(check 2>&1); status=$?
assert_ran "the release's seed failing is not a check failure" 2 'the seed of the release v1.0.0-alpha.1 failed' "$status" "$out"
assert_contains "the summary holds the seed's log" 'the seed timed out' "$(summary)"

reset
touch "$state/config-fails"
assert_exit "a release's unreadable compose file is not a check failure" 2 'could not read the compose file of the release v1.0.0-alpha.1' check

reset
touch "$state/pull-fails"
assert_exit 'a failed pull is not a check failure' 2 'could not pull mira/mira-api:1.0.0-alpha.1' check

reset
mv "$repo/.git/lfs/objects" "$work/objects"
assert_exit "a library git lfs cannot pull is not a check failure" 2 'could not pull the library of the release v1.0.0-alpha.1' check
assert_lacks 'a missing library starts nothing' 'compose' "$(calls)"
rm -rf "$repo/.git/lfs/objects"
mv "$work/objects" "$repo/.git/lfs/objects"

reset
out=$(cd "$repo" && env -u DOCKERHUB_USERNAME -u GITHUB_STEP_SUMMARY FAKE_STATE="$state" PATH="$bin:$PATH" TMPDIR="$work/tmp" \
  scripts/upgrade-check.sh --out "$work/out" new-api new-worker 2>&1); status=$?
assert_ran 'a release with no Docker Hub account is refused' 2 'DOCKERHUB_USERNAME' "$status" "$out"

reset
out=$(cd "$repo" && env -u GITHUB_STEP_SUMMARY FAKE_STATE="$state" PATH="$bin:$PATH" TMPDIR="$work/tmp" DOCKERHUB_USERNAME=mira \
  scripts/upgrade-check.sh --out "$work/out" new-api new-worker 2>&1 >/dev/null); status=$?
assert_ran 'with no step summary the summary goes to stderr' 0 '## Upgrade check: passed' "$status" "$out"

assert_exit 'one image is refused' 2 Usage "$repo/scripts/upgrade-check.sh" new-api
assert_exit 'an unknown option is refused' 2 Usage "$repo/scripts/upgrade-check.sh" --to x new-api new-worker

finish_tests
