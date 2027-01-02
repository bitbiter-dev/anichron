#!/usr/bin/env bash
# Usage: scripts/upgrade-check.sh [--from <ref>] [--out <dir>] <api-image> <worker-image>
#
# Upgrades the previous version's database to <api-image> and <worker-image>,
# images already built from this checkout (the CI job `Upgrade` builds them;
# a local run builds them first, `docs/development.md`, "Build the images"):
#   1. The previous version is the newest published GitHub release, drafts
#      skipped, its images the ones its own src/docker-compose.yml names for
#      $DOCKERHUB_USERNAME and that version (scripts/release-version.sh),
#      pulled. With --from, it is <ref>, every image it publishes
#      (scripts/published-images.sh) built from it as upgrade/<repo>:from, and
#      its images the ones its compose file names for upgrade and from.
#   2. The previous version's own E2E stack (its src/docker-compose.e2e.yml,
#      with E2E_LIBRARY its own media), as the compose project
#      anichron-upgrade on https://localhost:8444, starts with the previous
#      images, its database in the volume src/docker-compose.yml gives it
#      rather than on tmpfs, and the previous version's own seed fills it
#      (`pnpm upgrade-seed` in a worktree of it, src/Anichron.UI/upgrade/).
#      Then the dump of docs/self-hosting.md, "Back up", backs it up.
#   3. The history the previous version left must hold only ids this
#      checkout's migrations carry, and each of its migrations' <id>.cs must be
#      unchanged since the previous version.
#   4. On the checkout's E2E stack, with the same media, the new images migrate
#      it; when the previous Worker image runs as root, the doc's "Storage" gives
#      the proxies to the Worker's user; the new images start healthy on the same
#      database volume, the container recreated or not, and the checkout's
#      read-back (`pnpm upgrade-read-back`) finds everything the seed's manifest
#      lists.
#   5. When they added a migration, "Roll back": the doc's start with the
#      previous images and stack fails, anichron-migrate naming each added id, the API
#      and Worker not running and the history as it was; then the new images
#      start healthy again.
#   6. "Restore" by its first way, removing the database and its volume, loads
#      the dump for the previous images and stack, and the previous version's
#      read-back finds it all.
#   7. "Restore" by its second way, keeping the old volume, a new project
#      (anichron-upgrade-restored), loads the dump for the new images, and the
#      checkout's read-back finds it.
#      No restore may log a temporary password: anichron-migrate seeded no admin.
#   8. Unless the check already ended, each of those stacks is stopped before it
#      is replaced or removed, and its logs must hold no error that
#      scripts/stack-errors.json does not allow: in the run `upgrade`, and for the
#      refusal of step 5 `roll-back` (scripts/stack-errors.sh).
# The doc's commands are the bash blocks it marks <!-- upgrade-check: <name> -->,
# run from --out with src/docker-compose.yml swapped for the E2E stack in use
# and its database volume (scripts/doc-commands.sh); the proxy folder is the
# E2E stack's volume, so its copy is not run.
# The seed's entry point binds every release: `pnpm upgrade-seed` with
# UPGRADE_BASE_URL, UPGRADE_ADMIN_PASSWORD and UPGRADE_MANIFEST, and so does
# the read-back's: `pnpm upgrade-read-back` with UPGRADE_BASE_URL and
# UPGRADE_MANIFEST. The job runs the release's seed and read-back, so a PR that
# changes either runs `--from HEAD` locally.
#
# --out (default: a new temp dir) receives manifest.json, anichron.dump,
# seed.log, migrate.log, read-back.log, roll-back.log, self-hosting.log,
# read-back-{release,restored}.log, stack.log, errors.log and
# history-{before,after,roll-back}.txt. The summary goes to
# $GITHUB_STEP_SUMMARY, or stderr.
#
# Exit: 0 passed; 1 a check failed, or the previous version has no seed or no
# read-back; 2 usage, or a step outside the check failed.
set -euo pipefail

usage() {
  sed -n '2p' "$0" | sed 's/^# //' >&2
  exit 2
}

from=''
out=''
while [ "$#" -gt 0 ]; do
  case "$1" in
    --from) [ "$#" -ge 2 ] || usage; from="$2"; shift 2 ;;
    --out) [ "$#" -ge 2 ] || usage; out="$2"; shift 2 ;;
    -*) usage ;;
    *) break ;;
  esac
done
[ "$#" -eq 2 ] || usage
new_api="$1"
new_worker="$2"

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
source "$root/scripts/doc-commands.sh"
new_compose_file="$root/src/docker-compose.e2e.yml"
compose_file="$new_compose_file"
doc="$root/docs/self-hosting.md"
migrations=src/Anichron.Core/Migrations
base_url=https://localhost:8444
say() { printf 'upgrade-check: %s\n' "$*" >&2; }

label=''
old_api=''
old_worker=''
added=''
unknown=''
refusal=''
failures=()

summary() {
  local verdict="$1" failure
  {
    printf '## Upgrade check: %s\n\n' "$verdict"
    [ -z "$old_worker" ] || printf 'From %s (`%s`, `%s`) to `%s`, `%s`.\n\n' "$label" "$old_api" "$old_worker" "$new_api" "$new_worker"
    for failure in "${failures[@]}"; do printf -- '- %s\n' "$failure"; done
    [ "${#failures[@]}" -eq 0 ] || echo
    if [ -n "$added" ]; then
      printf 'Added migrations:\n\n'
      sed 's/.*/- `&`/' <<<"$added"
      echo
    fi
    [ -z "$refusal" ] || printf '%s\n\n' "$refusal"
    if [ "$verdict" != passed ]; then
      local log
      for log in errors migrate read-back roll-back self-hosting read-back-release read-back-restored seed; do
        [ -s "$out/$log.log" ] || continue
        printf '<details><summary>%s.log</summary>\n\n```text\n%s\n```\n\n</details>\n\n' "$log" "$(cat "$out/$log.log")"
      done
    fi
  } >>"${GITHUB_STEP_SUMMARY:-/dev/stderr}"
}

# broken <message>: a step outside the check failed.
broken() {
  failures+=("$1")
  say "$1"
  summary broken
  exit 2
}

# failed [message]: the check failed.
failed() {
  [ "$#" -eq 0 ] || failures+=("$1")
  printf '%s\n' "${failures[@]}" | sed 's/^/upgrade-check: /' >&2
  summary failed
  exit 1
}

if [ -z "$from" ]; then
  releases=$(gh release list --exclude-drafts --json tagName) || broken 'gh could not list the releases'
  tag=$(jq -r '.[0].tagName // empty' <<<"$releases")
  [ -n "$tag" ] || broken 'gh listed no published release'
  [ -n "${DOCKERHUB_USERNAME:-}" ] || broken 'DOCKERHUB_USERNAME names the Docker Hub account of the release images'
  if ! git -C "$root" rev-parse -q --verify "refs/tags/$tag^{commit}" >/dev/null; then
    git -C "$root" fetch -q --depth=1 origin "refs/tags/$tag:refs/tags/$tag" || broken "git could not fetch the tag $tag"
  fi
  rev=$(git -C "$root" rev-parse "refs/tags/$tag^{commit}")
  label="the release $tag"
  namespace=$DOCKERHUB_USERNAME
  version=$("$root/scripts/release-version.sh" "$tag" 2>&1) || broken "$version"
else
  rev=$(git -C "$root" rev-parse -q --verify "$from^{commit}") || broken "no commit $from"
  label="$from (${rev:0:12})"
  namespace=upgrade
  version=from
fi

[ -n "$out" ] || out=$(mktemp -d "${TMPDIR:-/tmp}/upgrade-check.XXXXXXXX")
mkdir -p "$out"
out="$(cd "$out" && pwd)"
say "writing to $out"
: >"$out/stack.log"
: >"$out/errors.log"
: >"$out/self-hosting.log"
work=$(cd "$(mktemp -d "${TMPDIR:-/tmp}/upgrade-check-from.XXXXXXXX")" && pwd)
previous="$work/previous"
database_file="$work/database.yml"

library=src/Anichron.UI/e2e/media/mira
export COMPOSE_PROJECT_NAME=anichron-upgrade E2E_PORT=8444 E2E_LIBRARY="$previous/$library"
compose() { docker compose -f "$compose_file" -f "$database_file" "$@"; }
export_images() { export E2E_API_IMAGE="$1" E2E_WORKER_IMAGE="$2"; }
# previous_version, new_version: the images, and the E2E stack they ship with.
previous_version() { export_images "$old_api" "$old_worker"; compose_file="$previous/src/docker-compose.e2e.yml"; }
new_version() { export_images "$new_api" "$new_worker"; compose_file="$new_compose_file"; }
database_container() { compose ps -q anichron-db; }
# database_volume: the volumes the running anichron-db mounts, one per line.
database_volume() {
  local container mounts
  container=$(database_container) || return 1
  mounts=$(docker container inspect --format '{{range .Mounts}}{{if eq .Type "volume"}}{{println .Name}}{{end}}{{end}}' "$container") || return 1
  sed '/^$/d' <<<"$mounts"
}
migration_history() {
  compose exec -T anichron-db sh -c 'psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -AtX -c "$1"' sh \
    'SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY 1'
}

stack_log() {
  printf '== %s ==\n' "$COMPOSE_PROJECT_NAME" >>"$out/stack.log"
  compose logs --no-color >>"$out/stack.log" 2>&1 || true
}

# judge <whose> <run> <stack-errors.sh argument>...: the check fails later when
# that log holds an unexpected error.
judge() {
  local whose="$1" judged=0
  shift
  printf '== %s ==\n' "$whose" >>"$out/errors.log"
  "$root/scripts/stack-errors.sh" "$@" >>"$out/errors.log" 2>&1 || judged=$?
  case "$judged" in
    0) ;;
    1) failures+=("$whose logged an unexpected error (errors.log)") ;;
    *) broken "the logs of $whose could not be judged (errors.log)" ;;
  esac
}
# judge_stack <whose>: judge on the running stack, which this stops.
judge_stack() { judge "$1" upgrade -f "$compose_file" -f "$database_file"; }

# remove_stacks: both projects, their volumes included.
remove_stacks() {
  local project
  for project in anichron-upgrade anichron-upgrade-restored; do
    COMPOSE_PROJECT_NAME=$project compose down --volumes --remove-orphans >/dev/null 2>&1 || true
  done
}

# volume_kept <volume>: whether that volume is there.
volume_kept() {
  local volumes
  volumes=$(docker volume ls --quiet) || broken 'docker could not list the volumes'
  grep -qxF -- "$1" <<<"$volumes"
}

started=false
clean_up() {
  if $started; then
    stack_log
    remove_stacks
  fi
  git -C "$root" worktree remove --force "$previous" >/dev/null 2>&1 || true
  rm -rf "$work"
  git -C "$root" worktree prune
}
trap clean_up EXIT

# run_doc_command <name>: runs that block from $out against the E2E stack.
run_doc_command() {
  local command
  command=$(doc_command "$doc" "$1") || failed "docs/self-hosting.md marks no single bash block \`upgrade-check: $1\`"
  say "running the doc's $1"
  printf '== %s ==\n' "$1" >>"$out/self-hosting.log"
  (cd "$out" && run_against "$compose_file" "$database_file" "$command") >>"$out/self-hosting.log" 2>&1
}

# doc_step <name>: run_doc_command, and the check fails with it.
doc_step() {
  run_doc_command "$1" || failed "the doc's \`$1\` failed (self-hosting.log)"
}

# read_back <ui-dir> <log>: the read-back of <ui-dir> against the manifest.
read_back() {
  UPGRADE_BASE_URL="$base_url" UPGRADE_MANIFEST="$out/manifest.json" \
    pnpm --dir "$1" upgrade-read-back >"$out/$2.log" 2>&1
}

# restore <what> <ui-dir> <log>: "Restore", steps 2-4, then the read-back of <ui-dir>.
restore() {
  local what="$1" ui="$2" log="$3" step
  for step in start-database load-dump start-rest; do doc_step "$step"; done
  compose up --detach --wait --quiet-pull >&2 || failed "$what did not become healthy after the restore (stack.log)"
  local logged=0
  "$root/scripts/migrate-passphrase.sh" "$compose_file" >/dev/null || logged=$?
  case "$logged" in
    0) failures+=("anichron-migrate seeded an admin into the database restored for $what") ;;
    3) ;;
    *) broken "docker could not read the log of anichron-migrate restored for $what" ;;
  esac
  read_back "$ui" "$log" || failures+=("the read-back did not find everything the seed made in the database restored for $what ($log.log)")
  judge_stack "$what, restored,"
}

yq '{"services": {"anichron-db": {"tmpfs": [], "volumes": .services["anichron-db"].volumes}}, "volumes": .volumes}
  | .services["anichron-db"].tmpfs tag = "!reset"' "$root/src/docker-compose.yml" >"$database_file" \
  || broken "yq could not read the database's volume from src/docker-compose.yml"

GIT_LFS_SKIP_SMUDGE=1 git -C "$root" worktree add -q --detach "$previous" "$rev" \
  || broken "git could not check out $label"
jq -e '.scripts["upgrade-seed"]' "$previous/src/Anichron.UI/package.json" >/dev/null 2>&1 \
  || failed "$label has no seed: its src/Anichron.UI/package.json has no upgrade-seed script"
jq -e '.scripts["upgrade-read-back"]' "$previous/src/Anichron.UI/package.json" >/dev/null 2>&1 \
  || failed "$label has no read-back: its src/Anichron.UI/package.json has no upgrade-read-back script"

if [ -n "$from" ]; then
  say "building the images of $label"
  (cd "$previous" && git lfs pull) || broken "git lfs could not pull the files of $label"
  images=$("$root/scripts/published-images.sh" "$previous/.github/workflows/ci.yml") \
    || broken "cannot tell which images $label publishes"
  built=()
  while IFS=$'\t' read -r repo dockerfile; do
    built+=("$namespace/$repo:$version")
    docker build --quiet -f "$previous/$dockerfile" -t "${built[-1]}" "$previous/src" >&2 </dev/null \
      || broken "the image $repo of $label did not build"
  done <<<"$images"
else
  (cd "$previous" && git lfs pull --include "$library") || broken "git lfs could not pull the library of $label"
fi
services=$(DOCKERHUB_USERNAME="$namespace" ANICHRON_VERSION="$version" \
  docker compose --env-file /dev/null -f "$previous/src/docker-compose.yml" config --format json) \
  || broken "docker could not read the compose file of $label"
old_api=$(jq -r '.services["anichron-api"].image' <<<"$services")
old_worker=$(jq -r '.services["anichron-worker"].image' <<<"$services")
if [ -n "$from" ]; then
  for image in "$old_api" "$old_worker"; do
    grep -qxF -- "$image" <<<"$(printf '%s\n' "${built[@]}")" \
      || broken "the compose file of $label names $image, which its ci.yml publishes no image for"
  done
else
  say "pulling the images of $label"
  docker pull --quiet "$old_api" >&2 || broken "docker could not pull $old_api"
  docker pull --quiet "$old_worker" >&2 || broken "docker could not pull $old_worker"
fi
worker_user=$(docker image inspect --format '{{.Config.User}}' "$old_worker") \
  || broken "docker could not inspect $old_worker"

say "starting $label on $base_url"
previous_version
started=true
remove_stacks
compose up --detach --wait --quiet-pull >&2 || broken "the stack of $label did not start"
volume=$(database_volume) || broken "docker could not inspect the database of $label"
[ -n "$volume" ] && [ "$(wc -l <<<"$volume")" -eq 1 ] || broken "the database of $label is in no single volume"
password=$("$root/scripts/migrate-passphrase.sh" "$compose_file") || broken "cannot read the temporary password of $label"

say "seeding with the seed of $label"
pnpm --dir "$previous/src/Anichron.UI" install --frozen-lockfile >&2 \
  || broken "pnpm could not install the UI dependencies of $label"
UPGRADE_BASE_URL="$base_url" UPGRADE_ADMIN_PASSWORD="$password" UPGRADE_MANIFEST="$out/manifest.json" \
  pnpm --dir "$previous/src/Anichron.UI" upgrade-seed >"$out/seed.log" 2>&1 \
  || broken "the seed of $label failed (seed.log)"
doc_step dump

judge_stack "$label"
migration_history >"$out/history-before.txt" || broken 'psql could not read the migration history'

unknown=$(comm -23 <(sort "$out/history-before.txt") \
  <(sed -n 's/.*\[Migration("\([^"]*\)")\].*/\1/p' "$root/$migrations"/*.Designer.cs | sort))
for id in $unknown; do
  failures+=("\`$id\` is in the history $label left, but this checkout has no such migration")
done
while read -r id; do
  if [ -z "$id" ] || grep -qxF -- "$id" <<<"$unknown"; then continue; fi
  changed=0
  git -C "$root" diff --quiet "$rev" -- "$migrations/$id.cs" || changed=$?
  case "$changed" in
    0) ;;
    1) failures+=("\`$id\` shipped in $label, and its \`$migrations/$id.cs\` has changed since") ;;
    *) broken "git could not compare $migrations/$id.cs with $label" ;;
  esac
done <"$out/history-before.txt"

say 'migrating with the new images'
new_version
migrated=0
compose run --rm -T --no-deps anichron-migrate >"$out/migrate.log" 2>&1 || migrated=$?
migration_history >"$out/history-after.txt" || broken 'psql could not read the migration history'
added=$(comm -13 <(sort "$out/history-before.txt") <(sort "$out/history-after.txt"))
[ "$migrated" -eq 0 ] || failed "anichron-migrate exited $migrated (migrate.log)"
judge 'the new anichron-migrate' upgrade --file anichron-migrate "$out/migrate.log"

case "${worker_user%%:*}" in
  '' | root | 0) doc_step own-proxies ;;
esac
compose up --detach --wait --quiet-pull >&2 || failed 'the new API or Worker did not become healthy (stack.log)'
new_volume=$(database_volume) || broken "docker could not inspect the new stack's database"
[ "$new_volume" = "$volume" ] \
  || broken "the new stack's database is not in the volume $volume of $label, so the seeded database is gone"

say 'reading back what the seed made'
pnpm --dir "$root/src/Anichron.UI" install --frozen-lockfile >&2 \
  || broken "pnpm could not install this checkout's UI dependencies"
found=0
read_back "$root/src/Anichron.UI" read-back || found=$?
judge_stack 'the new stack'
[ "$found" -eq 0 ] \
  || failed 'the read-back did not find everything the seed made (read-back.log)'

if [ -n "$added" ]; then
  say "rolling back: $label must refuse the upgraded database"
  previous_version
  if run_doc_command start; then
    failures+=("$label started on the database the new images migrated")
  else
    compose logs --no-color --no-log-prefix anichron-migrate >"$out/roll-back.log" 2>&1 \
      || broken 'docker could not read the log of the refusing anichron-migrate'
    judge "the refusal of $label" roll-back --file anichron-migrate "$out/roll-back.log"
    refusal="$label refused the upgraded database."
    running=$(compose ps --status running --services) || broken 'docker could not list the running services'
    if grep -qxE 'anichron-(api|worker)' <<<"$running"; then
      failures+=("$label's API or Worker started although anichron-migrate refused it")
    fi
    for id in $added; do
      grep -qF -- "$id" "$out/roll-back.log" || failures+=("$label refused the upgraded database without naming \`$id\` (roll-back.log)")
    done
  fi
  migration_history >"$out/history-roll-back.txt" || broken 'psql could not read the migration history'
  cmp -s "$out/history-after.txt" "$out/history-roll-back.txt" || failures+=("rolling back to $label changed the migration history")
  say 'running the new images again'
  new_version
  doc_step start
  compose up --detach --wait --quiet-pull >&2 || failed 'the new images did not become healthy again after the roll back (stack.log)'
  judge_stack 'the new stack after the roll back'
else
  refusal="No migration was added, so $label had nothing to refuse."
fi

say "restoring the back-up for $label into the removed database"
stack_log
previous_version
doc_step remove-database
! volume_kept "$volume" || failures+=("the doc's \`remove-database\` left the database's volume $volume")
restore "$label" "$previous/src/Anichron.UI" read-back-release

say 'restoring the back-up for the new images into a new project'
stack_log
doc_step keep-database
volume_kept "$volume" || failures+=("the doc's \`keep-database\` removed the database's volume $volume")
export COMPOSE_PROJECT_NAME=anichron-upgrade-restored
new_version
restore 'the new images' "$root/src/Anichron.UI" read-back-restored

[ "${#failures[@]}" -eq 0 ] || failed
summary passed
say "passed: $label upgrades to $new_api, $new_worker"
