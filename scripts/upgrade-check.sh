#!/usr/bin/env bash
# Usage: scripts/upgrade-check.sh [--from <ref>] [--out <dir>] <api-image> <worker-image>
#
# Upgrades the previous version's database to <api-image> and <worker-image>,
# images already built from this checkout (the CI job `Upgrade` builds them;
# a local run builds them first, `docs/development.md`, "Build the images"):
#   1. The previous version is the newest published GitHub release, drafts
#      skipped, its images $DOCKERHUB_USERNAME/anichron-{api,worker}:<tag
#      without v>, pulled. With --from, it is <ref>, its images built from it as
#      anichron-{api,worker}:upgrade-from.
#   2. The checkout's E2E stack (src/docker-compose.e2e.yml), as the compose
#      project anichron-upgrade on https://localhost:8444, starts with the
#      previous images, and the previous version's own seed fills it
#      (`pnpm upgrade-seed` in a worktree of it, src/Anichron.UI/upgrade/).
#   3. The history the previous version left must hold only ids this
#      checkout's migrations carry, and each of its migrations' <id>.cs must be
#      unchanged since the previous version.
#   4. The new images migrate it, start healthy, and the checkout's read-back
#      (`pnpm upgrade-read-back`) finds everything the seed's manifest lists.
# The seed's entry point binds every release: `pnpm upgrade-seed` with
# UPGRADE_BASE_URL, UPGRADE_ADMIN_PASSWORD and UPGRADE_MANIFEST. The job runs
# the release's seed, so a PR that changes the seed runs `--from HEAD` locally.
#
# --out (default: a new temp dir) receives manifest.json, seed.log,
# migrate.log, read-back.log, stack.log and history-{before,after}.txt. The
# summary goes to $GITHUB_STEP_SUMMARY, or stderr.
#
# Exit: 0 passed, or no release yet (a notice); 1 a check failed, or the
# previous version has no seed; 2 usage, or a step outside the check failed.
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
compose_file="$root/src/docker-compose.e2e.yml"
migrations=src/Anichron.Core/Migrations
base_url=https://localhost:8444
say() { printf 'upgrade-check: %s\n' "$*" >&2; }

label=''
old_api=''
old_worker=''
added=''
unknown=''
failures=()

summary() {
  local verdict="$1" failure
  {
    printf '## Upgrade check: %s\n\n' "$verdict"
    [ -z "$label" ] || printf 'From %s (`%s`, `%s`) to `%s`, `%s`.\n\n' "$label" "$old_api" "$old_worker" "$new_api" "$new_worker"
    for failure in "${failures[@]}"; do printf -- '- %s\n' "$failure"; done
    [ "${#failures[@]}" -eq 0 ] || echo
    if [ -n "$added" ]; then
      printf 'Added migrations:\n\n'
      sed 's/.*/- `&`/' <<<"$added"
      echo
    fi
    if [ "$verdict" != passed ]; then
      local log
      for log in migrate read-back seed; do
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
  releases=$(gh release list --exclude-drafts --json tagName,isDraft) || broken 'gh could not list the releases'
  tag=$(jq -r '[.[] | select(.isDraft | not)][0].tagName // empty' <<<"$releases")
  if [ -z "$tag" ]; then
    echo '::notice::No published release yet, so there is no database to upgrade from.'
    exit 0
  fi
  [ -n "${DOCKERHUB_USERNAME:-}" ] || broken 'DOCKERHUB_USERNAME names the Docker Hub account of the release images'
  if ! git -C "$root" rev-parse -q --verify "refs/tags/$tag^{commit}" >/dev/null; then
    git -C "$root" fetch -q --depth=1 origin "refs/tags/$tag:refs/tags/$tag" || broken "git could not fetch the tag $tag"
  fi
  rev=$(git -C "$root" rev-parse "refs/tags/$tag^{commit}")
  label="the release $tag"
  old_api="$DOCKERHUB_USERNAME/anichron-api:${tag#v}"
  old_worker="$DOCKERHUB_USERNAME/anichron-worker:${tag#v}"
else
  rev=$(git -C "$root" rev-parse -q --verify "$from^{commit}") || broken "no commit $from"
  label="$from (${rev:0:12})"
  old_api=anichron-api:upgrade-from
  old_worker=anichron-worker:upgrade-from
fi

[ -n "$out" ] || out=$(mktemp -d "${TMPDIR:-/tmp}/upgrade-check.XXXXXXXX")
mkdir -p "$out"
out="$(cd "$out" && pwd)"
say "writing to $out"
work=$(cd "$(mktemp -d "${TMPDIR:-/tmp}/upgrade-check-from.XXXXXXXX")" && pwd)
previous="$work/previous"

export COMPOSE_PROJECT_NAME=anichron-upgrade E2E_PORT=8444
compose() { docker compose -f "$compose_file" "$@"; }
export_images() { export E2E_API_IMAGE="$1" E2E_WORKER_IMAGE="$2"; }
migration_history() {
  compose exec -T anichron-db psql -U anichron_e2e -d anichron -AtX \
    -c 'SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY 1'
}

started=false
clean_up() {
  if $started; then
    compose logs --no-color >"$out/stack.log" 2>&1 || true
    compose down --volumes --remove-orphans >/dev/null 2>&1 || true
  fi
  git -C "$root" worktree remove --force "$previous" >/dev/null 2>&1 || true
  rm -rf "$work"
  git -C "$root" worktree prune
}
trap clean_up EXIT

GIT_LFS_SKIP_SMUDGE=1 git -C "$root" worktree add -q --detach "$previous" "$rev" \
  || broken "git could not check out $label"
jq -e '.scripts["upgrade-seed"]' "$previous/src/Anichron.UI/package.json" >/dev/null 2>&1 \
  || failed "$label has no seed: its src/Anichron.UI/package.json has no upgrade-seed script"

if [ -n "$from" ]; then
  say "building the images of $label"
  (cd "$previous" && git lfs pull) || broken "git lfs could not pull the files of $label"
  docker build --quiet -f "$previous/src/Anichron.API/Dockerfile" -t "$old_api" "$previous/src" >&2 \
    || broken "the API image of $label did not build"
  docker build --quiet -f "$previous/src/Anichron.Worker/Dockerfile" -t "$old_worker" "$previous/src" >&2 \
    || broken "the Worker image of $label did not build"
else
  say "pulling the images of $label"
  docker pull --quiet "$old_api" >&2 || broken "docker could not pull $old_api"
  docker pull --quiet "$old_worker" >&2 || broken "docker could not pull $old_worker"
fi

say "starting $label on $base_url"
export_images "$old_api" "$old_worker"
started=true
compose up --detach --wait --quiet-pull >&2 || broken "the stack of $label did not start"
password=$("$root/scripts/migrate-passphrase.sh" "$compose_file") || broken "$label logged no temporary password"

say "seeding with the seed of $label"
pnpm --dir "$previous/src/Anichron.UI" install --frozen-lockfile >&2 \
  || broken "pnpm could not install the UI dependencies of $label"
UPGRADE_BASE_URL="$base_url" UPGRADE_ADMIN_PASSWORD="$password" UPGRADE_MANIFEST="$out/manifest.json" \
  pnpm --dir "$previous/src/Anichron.UI" upgrade-seed >"$out/seed.log" 2>&1 \
  || broken "the seed of $label failed (seed.log)"

compose stop anichron-api anichron-worker >&2 || broken "the API and Worker of $label did not stop"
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
export_images "$new_api" "$new_worker"
migrated=0
compose run --rm -T --no-deps anichron-migrate >"$out/migrate.log" 2>&1 || migrated=$?
migration_history >"$out/history-after.txt" || broken 'psql could not read the migration history'
added=$(comm -13 <(sort "$out/history-before.txt") <(sort "$out/history-after.txt"))
[ "$migrated" -eq 0 ] || failed "anichron-migrate exited $migrated (migrate.log)"

compose up --detach --wait --quiet-pull >&2 || failed 'the new API or Worker did not become healthy (stack.log)'

say 'reading back what the seed made'
pnpm --dir "$root/src/Anichron.UI" install --frozen-lockfile >&2 \
  || broken "pnpm could not install this checkout's UI dependencies"
UPGRADE_BASE_URL="$base_url" UPGRADE_MANIFEST="$out/manifest.json" \
  pnpm --dir "$root/src/Anichron.UI" upgrade-read-back >"$out/read-back.log" 2>&1 \
  || failed 'the read-back did not find everything the seed made (read-back.log)'

[ "${#failures[@]}" -eq 0 ] || failed
summary passed
say "passed: $label upgrades to $new_api, $new_worker"
