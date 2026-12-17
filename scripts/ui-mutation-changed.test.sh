#!/usr/bin/env bash
# Tests for ui-mutation-changed.sh, ui-mutation-plan.sh and ui-mutation-shard.sh,
# which share ui-mutation-lib.sh. Run: scripts/ui-mutation-changed.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
script="$here/ui-mutation-changed.sh"
planner="$here/ui-mutation-plan.sh"
sharder="$here/ui-mutation-shard.sh"
failures=0

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }

work=$(mktemp -d "${TMPDIR:-/tmp}/ui-mutation-changed-test.XXXXXXXX") \
  || { echo 'could not create a temp dir' >&2; exit 1; }
trap 'rm -rf "$work"' EXIT

git_as_mira() { git -c user.name=mira -c user.email=mira@example.org "$@"; }

# A fresh repository per case, committed on `base`: logic files, a view, a
# test, a declaration file, a catalog and the measurement setup.
fixture() {
  local repo="$work/$1" ui="$work/$1/src/Anichron.UI"
  mkdir -p "$ui/src/app" "$ui/src/shared" "$ui/src/i18n/locales"
  cat > "$ui/stryker.config.json" <<'JSON'
{ "mutate": ["src/**/*.ts", "src/app/router.tsx", "!src/**/*.test.ts", "!src/**/*.d.ts", "!src/i18n/locales/**"] }
JSON
  echo '{}' > "$ui/package.json"
  echo 'export const a = 1;' > "$ui/src/shared/a.ts"
  echo 'export const b = 1;' > "$ui/src/shared/b.ts"
  echo 'export const r = 1;' > "$ui/src/app/router.tsx"
  echo 'export const v = 1;' > "$ui/src/app/View.tsx"
  echo 'export {};' > "$ui/src/shared/a.test.ts"
  echo 'export {};' > "$ui/src/shared/types.d.ts"
  echo '{}' > "$ui/src/i18n/locales/en.json"
  printf 'reports/\nnode_modules\n' > "$ui/.gitignore"
  echo 'readme' > "$repo/README.md"
  git -C "$repo" init -q -b base
  git -C "$repo" add -A
  git_as_mira -C "$repo" commit -qm base
  mkdir -p "$work/state/$1"
  printf '%s' "$repo"
}

commit_all() { git -C "$1" add -A && git_as_mira -C "$1" commit -qm "$2"; }

# A local baseline measured on <commit>, or with no recorded commit when it is
# empty.
local_baseline() {
  local reports="$1/src/Anichron.UI/reports"
  mkdir -p "$reports"
  echo '{"from":"local"}' > "$reports/stryker-incremental.json"
  if [ -n "$2" ]; then echo "$2" > "$reports/stryker-incremental.commit"; fi
}

# Master's artifacts: <id> <head_sha> <content> triples, newest first.
artifacts() {
  local state="$work/state/$(basename "$1")" list='' sep=''
  shift
  while [ "$#" -gt 0 ]; do
    list+="$sep"$(printf '{"id":%s,"expired":false,"workflow_run":{"head_branch":"master","head_sha":"%s"}}' "$1" "$2")
    echo "$3" > "$state/$1.json"
    sep=,
    shift 3
  done
  echo "{\"artifacts\":[$list]}" > "$state/ui-mutation-incremental.list"
}

# The weekly full run's baseline, published at <created_at> by run 901. Newer
# weekly runs have none yet (903) or an expired one (902); an older one (900)
# published earlier. None is in master's listing, which pages only the newest.
weekly_baseline() {
  local state="$work/state/$(basename "$1")"
  echo '{"workflow_runs":[{"id":903},{"id":902},{"id":901},{"id":900}]}' > "$state/mutation-divergence.yml.runs"
  echo '{"artifacts":[]}' > "$state/run-903-ui-mutation-incremental.list"
  echo '{"artifacts":[{"expired":true,"created_at":"2099-01-01T00:00:00Z"}]}' > "$state/run-902-ui-mutation-incremental.list"
  printf '{"artifacts":[{"expired":false,"created_at":"%s"}]}\n' "$2" > "$state/run-901-ui-mutation-incremental.list"
  echo '{"artifacts":[{"expired":false,"created_at":"2026-11-29T03:00:00Z"}]}' > "$state/run-900-ui-mutation-incremental.list"
}

# A run of pull request 7: artifact <id> uploaded at <created_at> by run
# <run-id>, started at <started>, holding <content> (none when empty: the zip
# cannot be fetched), the commit it measured (none when empty) and the setup
# fingerprint it measured under: HEAD's by default, none for `-`. The run's
# head_sha is never the measured commit.
pr_run() {
  local state="$work/state/$(basename "$1")" list
  list="$state/ui-mutation-run-7.list"
  [ -f "$list" ] || echo '{"artifacts":[]}' > "$list"
  [ -f "$state/mutation-divergence.yml.runs" ] || echo '{"workflow_runs":[]}' > "$state/mutation-divergence.yml.runs"
  jq -c --argjson id "$2" --arg at "$3" --argjson run "$4" \
    '.artifacts += [{"id":$id,"expired":false,"created_at":$at,"workflow_run":{"id":$run,"head_sha":"feedfacefeedfacefeedfacefeedfacefeedface"}}]' \
    "$list" > "$state/list.tmp" && mv "$state/list.tmp" "$list"
  printf '{"id":%s,"run_started_at":"%s"}\n' "$4" "$6" > "$state/run-$4.json"
  if [ -n "$7" ]; then echo "$7" > "$state/$2.json"; fi
  if [ -n "$5" ]; then echo "$5" > "$state/$2.commit"; fi
  case "${8-}" in
    -) ;;
    '') fingerprint_of "$1" > "$state/$2.setup" ;;
    *) echo "$8" > "$state/$2.setup" ;;
  esac
}

# Fakes: gh from scripts/fixtures/fake-gh; pnpm records Stryker's arguments, writes
# a baseline unless $PNPM_WRITES is 0, and exits $PNPM_STATUS.
# `pnpm exec node` runs the UI's own node ($NODE_BIN), for the scope check.
NODE_BIN=$(cd "$here/../src/Anichron.UI" && pnpm exec node -e 'console.log(process.execPath)') \
  || { echo 'cannot find the UI'\''s node; install src/Anichron.UI first' >&2; exit 1; }
export NODE_BIN
mkdir -p "$work/bin"
cat > "$work/bin/pnpm" <<'SH'
#!/usr/bin/env bash
if [ "$1 $2" = 'exec node' ]; then exec "$NODE_BIN" "${@:3}"; fi
echo "stryker:${*:3}"
if [ "${PNPM_WRITES:-1}" = 1 ]; then mkdir -p reports && echo '{"from":"run"}' > reports/stryker-incremental.json; fi
exit "${PNPM_STATUS:-0}"
SH
chmod +x "$work/bin/pnpm"

# invoke_script <script> <repo> <args...>: runs it in <repo> with the fakes.
invoke_script() {
  local runner="$1" repo="$2"
  shift 2
  (cd "$repo" && PATH="$here/fixtures/fake-gh:$work/bin:$PATH" GH_STATE="$work/state/$(basename "$repo")" \
    WITH_LOCK_POLL_SECONDS=1 "$runner" "$@" 2>&1)
}

invoke() { invoke_script "$script" "$1" --base base "${@:2}"; }

check() {
  local label="$1" repo="$2" want="$3" out status
  out=$(invoke "$repo" --print "${@:4}"); status=$?
  if [ "$status" -ne 0 ]; then
    fail "$label" "exit 0 with '$want'" "exit $status with: $out"
  elif [ "$out" != "$want" ]; then
    fail "$label" "$want" "$out"
  else
    pass "$label"
  fi
}

run_check() {
  local label="$1" repo="$2" want_status="$3" needle="$4" out status
  out=$(invoke "$repo" "${@:5}"); status=$?
  if [ "$status" -ne "$want_status" ]; then
    fail "$label" "exit $want_status" "exit $status with: $out"
  elif [[ "$out" != *"$needle"* ]]; then
    fail "$label" "output containing '$needle'" "$out"
  else
    pass "$label"
  fi
}

file_is() {
  local label="$1" file="$2" want="$3" actual
  actual=$(cat "$file" 2>/dev/null || echo '<missing>')
  if [ "$actual" = "$want" ]; then pass "$label"; else fail "$label" "$want" "$actual"; fi
}

head_of() { git -C "$1" rev-parse HEAD; }
fingerprint_of() { (cd "$1" && "$script" --fingerprint); }

echo 'ui-mutation-changed.sh'

repo=$(fixture artifacts)
names=$(cd "$repo" && "$script" --artifacts --pr 42)
want="incremental=ui-mutation-incremental
pr=ui-mutation-pr-$(git -C "$repo" rev-parse 'HEAD^{tree}')
plan=ui-mutation-plan
shard=ui-mutation-shard-
run=ui-mutation-run-42"
[ "$names" = "$want" ] && pass '--artifacts names every artifact, by tree and pull request' \
  || fail '--artifacts names every artifact, by tree and pull request' "$want" "$names"
names=$(cd "$repo" && "$script" --artifacts)
[[ "$names" != *run=* ]] && pass '--artifacts names no run without --pr' \
  || fail '--artifacts names no run without --pr' 'no run=' "$names"
names=$(cd "$repo" && "$script" --artifacts --pr 0)
[[ "$names" != *run=* ]] && [[ "$names" == *pr=ui-mutation-pr-* ]] && pass '--artifacts --pr 0, a full sweep, names no run' \
  || fail '--artifacts --pr 0, a full sweep, names no run' 'pr= and no run=' "$names"
out=$(cd "$repo" && "$planner" --pr seven "$work/x.json" 2>&1); status=$?
[ "$status" -eq 2 ] && pass 'the planner refuses a --pr that is no number' || fail 'the planner refuses a --pr that is no number' 'exit 2' "exit $status: $out"
out=$(cd "$repo" && "$planner" --pr 7 2>&1); status=$?
[ "$status" -eq 2 ] && pass 'the planner needs a plan file' || fail 'the planner needs a plan file' 'exit 2' "exit $status: $out"
out=$(cd "$repo" && "$sharder" 1 2>&1); status=$?
[ "$status" -eq 2 ] && pass 'a shard needs a plan' || fail 'a shard needs a plan' 'exit 2' "exit $status: $out"

repo=$(fixture none)
echo 'changed' >> "$repo/README.md"
check 'a change outside the UI mutates nothing' "$repo" \
  'nothing changed under src/Anichron.UI since base; nothing to mutate'

repo=$(fixture logic)
local_baseline "$repo" "$(head_of "$repo")"
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
echo 'export const c = 1;' > "$repo/src/Anichron.UI/src/shared/c.ts"
check 'changed logic runs incrementally' "$repo" ''

repo=$(fixture view)
local_baseline "$repo" "$(head_of "$repo")"
echo 'export const v = 2;' > "$repo/src/Anichron.UI/src/app/View.tsx"
git -C "$repo" rm -q src/Anichron.UI/src/shared/a.test.ts
check 'a changed view or deleted test runs incrementally' "$repo" ''

repo=$(fixture config)
local_baseline "$repo" "$(head_of "$repo")"
echo '{ "mutate": ["src/**/*.ts"] }' > "$repo/src/Anichron.UI/stryker.config.json"
echo '{"name":"ui"}' > "$repo/src/Anichron.UI/package.json"
check 'a measurement setup changed since the baseline runs incrementally and names it' "$repo" \
  $'the measurement setup changed since the baseline\'s commit: package.json stryker.config.json; incremental here, the master push re-measures every mutant'

repo=$(fixture lockfile)
local_baseline "$repo" "$(head_of "$repo")"
echo 'lock' > "$repo/src/Anichron.UI/pnpm-lock.yaml"
echo 'export {};' > "$repo/src/Anichron.UI/vite.config.ts"
check 'a new lockfile or Vite config runs incrementally and names them' "$repo" \
  $'the measurement setup changed since the baseline\'s commit: pnpm-lock.yaml vite.config.ts; incremental here, the master push re-measures every mutant'

repo=$(fixture behind)
measured=$(head_of "$repo")
echo '{"name":"ui"}' > "$repo/src/Anichron.UI/package.json"
commit_all "$repo" 'master moves on'
git -C "$repo" checkout -q -b topic
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
local_baseline "$repo" "$measured"
check 'a setup change between the baseline and the merge-base runs incrementally' "$repo" \
  $'the measurement setup changed since the baseline\'s commit: package.json; incremental here, the master push re-measures every mutant'

repo=$(fixture measured)
git -C "$repo" checkout -q -b topic
echo '{"name":"ui"}' > "$repo/src/Anichron.UI/package.json"
commit_all "$repo" 'setup'
local_baseline "$repo" "$(head_of "$repo")"
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
check 'a setup change the baseline was measured on runs incrementally' "$repo" ''

repo=$(fixture unknown)
local_baseline "$repo" ''
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
check 'a baseline with no recorded commit is discarded' "$repo" \
  $'discarding the local baseline; the commit it was measured on is unknown\nno incremental baseline from master; every mutant runs'
[ ! -e "$repo/src/Anichron.UI/reports/stryker-incremental.json" ] \
  && pass 'the discarded baseline is gone' || fail 'the discarded baseline is gone' 'no file' 'a file'

repo=$(fixture foreign)
local_baseline "$repo" 0123456789abcdef0123456789abcdef01234567
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
artifacts "$repo" 42 "$(head_of "$repo")" '{"from":"master"}'
check 'a baseline whose commit is not here is replaced from master' "$repo" \
  $'discarding the local baseline; the commit it was measured on is unknown\nseeded the incremental baseline from master\'s artifact at '"$(head_of "$repo")"
file_is 'the replacement is master'\''s' "$repo/src/Anichron.UI/reports/stryker-incremental.json" '{"from":"master"}'

repo=$(fixture setup)
check '--setup prints the measurement setup' "$repo" \
  $'src/Anichron.UI/stryker.config.json\nsrc/Anichron.UI/vite.config.ts\nsrc/Anichron.UI/package.json\nsrc/Anichron.UI/pnpm-lock.yaml' --setup

repo=$(fixture all)
check '--all runs every mutant with no changes' "$repo" '--force' --all

repo=$(fixture nobase)
out=$(cd "$repo" && "$script" --base missing --print 2>&1); status=$?
if [ "$status" -eq 2 ]; then pass 'an unknown base exits 2'; else fail 'an unknown base exits 2' 'exit 2' "exit $status with: $out"; fi

repo=$(fixture seeded)
first=$(head_of "$repo")
echo 'export const b = 2;' > "$repo/src/Anichron.UI/src/shared/b.ts"
commit_all "$repo" second
second=$(head_of "$repo")
echo '{"name":"ui"}' > "$repo/src/Anichron.UI/package.json"
git -C "$repo" checkout -q -b topic
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
artifacts "$repo" \
  9 0123456789abcdef0123456789abcdef01234567 '{"from":"unknown"}' \
  8 "$first" '{"from":"first"}' \
  7 "$second" '{"from":"second"}'
check 'a seed from master is the newest ancestor, and its commit drives the setup check' "$repo" \
  $'seeded the incremental baseline from master\'s artifact at '"$second"$'\nthe measurement setup changed since the baseline\'s commit: package.json; incremental here, the master push re-measures every mutant'
file_is 'the seed lands where Stryker reads it' "$repo/src/Anichron.UI/reports/stryker-incremental.json" '{"from":"second"}'
file_is 'the seed records its commit' "$repo/src/Anichron.UI/reports/stryker-incremental.commit" "$second"

repo=$(fixture kept)
local_baseline "$repo" "$(head_of "$repo")"
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
artifacts "$repo" 42 "$(head_of "$repo")" '{"from":"master"}'
PNPM_WRITES=0 run_check 'a local baseline is kept' "$repo" 0 'stryker:'
file_is 'a local baseline is not replaced' "$repo/src/Anichron.UI/reports/stryker-incremental.json" '{"from":"local"}'

repo=$(fixture unseeded)
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
run_check 'no artifact runs every mutant' "$repo" 0 'no incremental baseline from master; every mutant runs'
file_is 'a run records HEAD as its baseline'\''s commit' "$repo/src/Anichron.UI/reports/stryker-incremental.commit" "$(head_of "$repo")"

repo=$(fixture dirty)
local_baseline "$repo" "$(head_of "$repo")"
echo '{"name":"ui"}' > "$repo/src/Anichron.UI/package.json"
run_check 'a run on an uncommitted setup' "$repo" 0 'stryker:run'
file_is 'records no commit' "$repo/src/Anichron.UI/reports/stryker-incremental.commit" '<missing>'
file_is 'nor a setup' "$repo/src/Anichron.UI/reports/stryker-incremental.setup" '<missing>'

repo=$(fixture crashed)
before=$(head_of "$repo")
local_baseline "$repo" "$before"
git -C "$repo" checkout -q -b topic
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
commit_all "$repo" change
PNPM_WRITES=0 PNPM_STATUS=1 run_check 'a run that writes no baseline' "$repo" 1 'stryker:'
file_is 'keeps the baseline'\''s commit' "$repo/src/Anichron.UI/reports/stryker-incremental.commit" "$before"

repo=$(fixture stale)
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
mkdir -p "$repo/src/Anichron.UI/.stryker-tmp/sandbox-old"
run_check 'a run clears sandboxes an aborted run left' "$repo" 0 'stryker:'
if [ ! -e "$repo/src/Anichron.UI/.stryker-tmp" ]; then pass 'the stale sandbox is gone'; else fail 'the stale sandbox is gone' 'no .stryker-tmp' "$(ls "$repo/src/Anichron.UI/.stryker-tmp")"; fi

repo=$(fixture failing)
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
PNPM_STATUS=2 run_check 'a run below the threshold fails with its status' "$repo" 2 'stryker:'

reports_of() { printf '%s' "$1/src/Anichron.UI/reports"; }

repo=$(fixture pr-none)
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
artifacts "$repo" 42 "$(head_of "$repo")" '{"from":"master"}'
check 'with --pr and no run of the PR, master seeds' "$repo" \
  $'seeded the incremental baseline from master\'s artifact at '"$(head_of "$repo")" --pr 7
file_is 'master'\''s file is the seed' "$(reports_of "$repo")/stryker-incremental.json" '{"from":"master"}'

repo=$(fixture pr-newest)
first=$(head_of "$repo")
echo 'export const b = 2;' > "$repo/src/Anichron.UI/src/shared/b.ts"
commit_all "$repo" second
second=$(head_of "$repo")
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
artifacts "$repo" 42 "$first" '{"from":"master"}'
pr_run "$repo" 51 2026-12-02T10:00:00Z 501 "$second" 2026-12-02T09:00:00Z '{"from":"failed run"}'
pr_run "$repo" 50 2026-12-01T10:00:00Z 500 "$first" 2026-12-01T09:00:00Z '{"from":"passing run"}'
check 'the PR'\''s newest run seeds, whatever its outcome, with no weekly baseline' "$repo" \
  $'seeded the incremental baseline from the PR\'s run at '"$second" --pr 7
file_is 'the PR run'\''s file is the seed' "$(reports_of "$repo")/stryker-incremental.json" '{"from":"failed run"}'
file_is 'the commit the PR run measured is its commit' "$(reports_of "$repo")/stryker-incremental.commit" "$second"

repo=$(fixture pr-after-weekly)
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
artifacts "$repo" 42 "$(head_of "$repo")" '{"from":"master"}'
weekly_baseline "$repo" 2026-12-06T03:00:00Z
pr_run "$repo" 50 2026-12-07T10:00:00Z 500 "$(head_of "$repo")" 2026-12-06T03:00:01Z '{"from":"pr"}'
check 'a PR run started after the newest weekly baseline seeds' "$repo" \
  $'seeded the incremental baseline from the PR\'s run at '"$(head_of "$repo")" --pr 7
file_is 'the PR run after the weekly baseline is the seed' "$(reports_of "$repo")/stryker-incremental.json" '{"from":"pr"}'

repo=$(fixture pr-before-weekly)
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
artifacts "$repo" 42 "$(head_of "$repo")" '{"from":"master"}'
weekly_baseline "$repo" 2026-12-06T03:00:00Z
pr_run "$repo" 50 2026-12-07T10:00:00Z 500 "$(head_of "$repo")" 2026-12-06T02:59:59Z '{"from":"pr"}'
check 'a PR run started before the newest weekly baseline is skipped for master'\''s' "$repo" \
  $'the PR\'s run predates the weekly full run; seeded the incremental baseline from master\'s artifact at '"$(head_of "$repo")" --pr 7
file_is 'master'\''s file replaces the skipped run' "$(reports_of "$repo")/stryker-incremental.json" '{"from":"master"}'

repo=$(fixture pr-unknown-run)
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
artifacts "$repo" 42 "$(head_of "$repo")" '{"from":"master"}'
weekly_baseline "$repo" 2026-12-06T03:00:00Z
pr_run "$repo" 50 2026-12-07T10:00:00Z 500 "$(head_of "$repo")" 2026-12-07T09:00:00Z '{"from":"pr"}'
rm "$work/state/pr-unknown-run/run-500.json"
check 'a PR run whose start cannot be read is skipped for master'\''s' "$repo" \
  $'the PR\'s run cannot be checked or fetched; seeded the incremental baseline from master\'s artifact at '"$(head_of "$repo")" --pr 7

repo=$(fixture pr-unfetchable)
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
artifacts "$repo" 42 "$(head_of "$repo")" '{"from":"master"}'
pr_run "$repo" 50 2026-12-07T10:00:00Z 500 "$(head_of "$repo")" 2026-12-07T09:00:00Z ''
check 'a PR run that cannot be fetched falls back to master'\''s' "$repo" \
  $'the PR\'s run cannot be checked or fetched; seeded the incremental baseline from master\'s artifact at '"$(head_of "$repo")" --pr 7
file_is 'master'\''s file replaces the unfetchable run' "$(reports_of "$repo")/stryker-incremental.json" '{"from":"master"}'

repo=$(fixture pr-unfetched-commit)
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
pr_run "$repo" 50 2026-12-07T10:00:00Z 500 0123456789abcdef0123456789abcdef01234567 2026-12-07T09:00:00Z '{"from":"pr"}'
check 'a PR run under this setup whose commit is not here seeds' "$repo" \
  "seeded the incremental baseline from the PR's run, measured under this setup on a commit this checkout lacks" --pr 7
file_is 'the PR run'\''s file is the seed without a commit' "$(reports_of "$repo")/stryker-incremental.json" '{"from":"pr"}'
file_is 'no commit is recorded for it' "$(reports_of "$repo")/stryker-incremental.commit" '<missing>'

repo=$(fixture pr-other-setup)
first=$(head_of "$repo")
before=$(fingerprint_of "$repo")
echo '{"name":"ui"}' > "$repo/src/Anichron.UI/package.json"
commit_all "$repo" 'master bumps the setup'
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
artifacts "$repo" 42 "$(head_of "$repo")" '{"from":"master"}'
pr_run "$repo" 50 2026-12-07T10:00:00Z 500 "$first" 2026-12-07T09:00:00Z '{"from":"pr"}' "$before"
check 'a PR run measured under another setup is skipped for master'\''s' "$repo" \
  $'the PR\'s run was measured under another setup; seeded the incremental baseline from master\'s artifact at '"$(head_of "$repo")" --pr 7
file_is 'master'\''s file replaces the run under another setup' "$(reports_of "$repo")/stryker-incremental.json" '{"from":"master"}'

repo=$(fixture pr-no-setup)
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
artifacts "$repo" 42 "$(head_of "$repo")" '{"from":"master"}'
pr_run "$repo" 50 2026-12-07T10:00:00Z 500 "$(head_of "$repo")" 2026-12-07T09:00:00Z '{"from":"pr"}' -
check 'a PR run that names no setup is skipped for master'\''s' "$repo" \
  $'the PR\'s run was measured under another setup; seeded the incremental baseline from master\'s artifact at '"$(head_of "$repo")" --pr 7

repo=$(fixture fingerprint)
before=$(fingerprint_of "$repo")
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
commit_all "$repo" 'logic'
[ "$(fingerprint_of "$repo")" = "$before" ] \
  && pass 'a UI change outside the setup keeps the fingerprint' || fail 'a UI change outside the setup keeps the fingerprint' "$before" "$(fingerprint_of "$repo")"
for file in stryker.config.json vite.config.ts package.json pnpm-lock.yaml; do
  echo "changed $file" > "$repo/src/Anichron.UI/$file"
  commit_all "$repo" "$file"
  after=$(fingerprint_of "$repo")
  [ -n "$after" ] && [ "$after" != "$before" ] \
    && pass "a changed $file changes the fingerprint" || fail "a changed $file changes the fingerprint" "not $before" "$after"
  before=$after
done

repo=$(fixture records)
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
run_check 'a run under the committed setup' "$repo" 0 'stryker:'
file_is 'records HEAD'\''s setup' "$(reports_of "$repo")/stryker-incremental.setup" "$(fingerprint_of "$repo")"

repo=$(fixture records-seed)
seeded=$(head_of "$repo")
seeded_setup=$(fingerprint_of "$repo")
echo '{"name":"ui"}' > "$repo/src/Anichron.UI/package.json"
commit_all "$repo" 'the setup moves on'
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
artifacts "$repo" 42 "$seeded" '{"from":"master"}'
run_check 'an incremental run from a seed under another setup' "$repo" 0 'the measurement setup changed'
file_is 'records the seed'\''s commit' "$(reports_of "$repo")/stryker-incremental.commit" "$seeded"
file_is 'and the seed'\''s setup' "$(reports_of "$repo")/stryker-incremental.setup" "$seeded_setup"

repo=$(fixture pr-wrote-nothing)
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
artifacts "$repo" 42 "$(head_of "$repo")" '{"from":"master"}'
PNPM_WRITES=0 PNPM_STATUS=1 run_check 'with --pr, a run that writes no baseline' "$repo" 1 'stryker:' --pr 7
file_is 'leaves no file to upload' "$(reports_of "$repo")/stryker-incremental.json" '<missing>'
file_is 'nor its seed'\''s commit' "$(reports_of "$repo")/stryker-incremental.commit" '<missing>'
file_is 'nor its seed'\''s setup' "$(reports_of "$repo")/stryker-incremental.setup" '<missing>'

repo=$(fixture pr-wrote)
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
artifacts "$repo" 42 "$(head_of "$repo")" '{"from":"master"}'
PNPM_STATUS=1 run_check 'with --pr, a failed run that writes a baseline' "$repo" 1 'stryker:' --pr 7
file_is 'leaves its file to upload' "$(reports_of "$repo")/stryker-incremental.json" '{"from":"run"}'

# The UI's installed packages, for the scope check (ui-mutation-scope.mjs).
with_packages() { ln -s "$here/../src/Anichron.UI/node_modules" "$1/src/Anichron.UI/node_modules"; }

# A baseline measured on <commit> (none when empty) holding, for each
# <path>:<mutants>[:<test-id>[:static[:<from>[-<to>]]]] argument, that many
# more mutants of <path> on lines <from> to <to> (line 1 by default), covered
# by <test-id> or by nothing, and static when asked. Each file's source is its
# content now. Test ids 0 and 1 are in src/shared/a.test.ts, 2 in
# src/shared/other.test.ts.
mutants_baseline() {
  local repo="$1" reports="$1/src/Anichron.UI/reports" commit="$2" files='{}' spec path count test static lines source
  source="$work/$(basename "$1").source"
  shift 2
  for spec in "$@"; do
    IFS=: read -r path count test static lines <<<"$spec"
    cat "$repo/src/Anichron.UI/$path" > "$source" 2>/dev/null || : > "$source"
    files=$(jq -c --arg path "$path" --argjson count "$count" --arg test "$test" --arg static "$static" \
      --arg lines "${lines:-1}" --rawfile source "$source" '
      ($lines | split("-") | map(tonumber)) as [$from, $to]
      | .[$path] = ((.[$path] // {language: "typescript", source: $source, mutants: []})
        | .mutants += [range(.mutants | length; (.mutants | length) + $count) | {id: tostring, status: "Killed",
            static: ($static == "static"), coveredBy: (if $test == "" then [] else [$test] end),
            location: {start: {line: $from, column: 1}, end: {line: ($to // $from), column: 2}}}])' <<<"$files")
  done
  mkdir -p "$reports"
  jq '{schemaVersion: "1.0", files: ., testFiles: {
    "src/shared/a.test.ts": {tests: [{id: "0", name: "a"}, {id: "1", name: "b"}]},
    "src/shared/other.test.ts": {tests: [{id: "2", name: "c"}]}}}' <<<"$files" > "$reports/stryker-incremental.json"
  if [ -n "$commit" ]; then echo "$commit" > "$reports/stryker-incremental.commit"; fi
}

plan_of() { cat "$work/$1.plan.json" 2>/dev/null || echo '<missing>'; }

plan_check() {
  local label="$1" repo="$2" filter="$3" want="$4" actual
  actual=$(jq -c "$filter" "$work/$(basename "$repo").plan.json" 2>&1 || echo '<missing>')
  if [ "$actual" = "$want" ]; then pass "$label"; else fail "$label" "$want" "$actual"; fi
}

plan() { invoke_script "$planner" "$1" --base base "${@:2}" "$work/$(basename "$1").plan.json"; }

config_mutate='["src/**/*.ts","src/app/router.tsx","!src/**/*.test.ts","!src/**/*.d.ts","!src/i18n/locales/**"]'

repo=$(fixture plan-none)
with_packages "$repo"
echo 'changed' >> "$repo/README.md"
out=$(plan "$repo"); status=$?
[ "$status" -eq 0 ] && [[ "$out" == *'nothing to mutate'* ]] \
  && pass '--plan with no UI change' || fail '--plan with no UI change' 'exit 0, nothing to mutate' "exit $status with: $out"
plan_check 'plans no shard' "$repo" '{shards, split}' '{"shards":[],"split":[]}'

repo=$(fixture plan-small)
with_packages "$repo"
mutants_baseline "$repo" "$(head_of "$repo")" src/shared/a.ts:150 src/shared/b.ts:40
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
out=$(plan "$repo"); status=$?
[ "$status" -eq 0 ] && pass '--plan under the split bar' || fail '--plan under the split bar' 'exit 0' "exit $status with: $out"
plan_check 'plans one shard' "$repo" '{shards, split, estimate}' '{"shards":[{"shard":1}],"split":[],"estimate":{"total":150,"shards":[150]}}'
plan_check 'and records the mutate list' "$repo" '.mutate' "$config_mutate"
[[ "$out" == *'stryker:'* ]] && fail 'and runs no Stryker' 'no stryker call' "$out" || pass 'and runs no Stryker'

repo=$(fixture plan-split)
with_packages "$repo"
mutants_baseline "$repo" "$(head_of "$repo")" src/shared/a.ts:150 src/shared/b.ts:120 src/app/router.tsx:30
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
echo 'export const b = 2;' > "$repo/src/Anichron.UI/src/shared/b.ts"
echo 'export const r = 2;' > "$repo/src/Anichron.UI/src/app/router.tsx"
out=$(plan "$repo"); status=$?
[ "$status" -eq 0 ] && [[ "$out" == *'2 shards'* ]] \
  && pass '--plan over the split bar' || fail '--plan over the split bar' 'exit 0, 2 shards' "exit $status with: $out"
plan_check 'splits whole files, the largest first, onto the lighter shard' "$repo" '{shards, split, estimate}' \
  '{"shards":[{"shard":1},{"shard":2}],"split":["src/app/router.tsx","src/shared/b.ts"],"estimate":{"total":300,"shards":[150,150]}}'

repo=$(fixture plan-tests)
with_packages "$repo"
echo 'export const c = 1;' > "$repo/src/Anichron.UI/src/shared/c.ts"
commit_all "$repo" 'c'
mutants_baseline "$repo" "$(head_of "$repo")" src/shared/a.ts:130:0 src/shared/b.ts:90:1 src/shared/c.ts:20:2 src/app/router.tsx:5::static
echo 'export {}; // changed' > "$repo/src/Anichron.UI/src/shared/a.test.ts"
plan "$repo" >/dev/null
plan_check 'a changed test file re-tests the mutants its tests cover, and the static ones' "$repo" '{split, estimate}' \
  '{"split":["src/app/router.tsx","src/shared/b.ts"],"estimate":{"total":225,"shards":[130,95]}}'

repo=$(fixture plan-scope)
with_packages "$repo"
echo 'export const c = 1;' > "$repo/src/Anichron.UI/src/shared/c.ts"
echo 'export const d = 1;' > "$repo/src/Anichron.UI/src/shared/d.ts"
commit_all "$repo" 'c and d'
mutants_baseline "$repo" "$(head_of "$repo")" src/shared/a.ts:150 src/shared/b.ts:500 src/shared/c.ts:100 src/shared/d.ts:400
jq '.mutate += ["!src/shared/b.ts"]' "$repo/src/Anichron.UI/stryker.config.json" > "$work/config.tmp" \
  && mv "$work/config.tmp" "$repo/src/Anichron.UI/stryker.config.json"
git -C "$repo" rm -q src/Anichron.UI/src/shared/d.ts
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
echo 'export const b = 2;' > "$repo/src/Anichron.UI/src/shared/b.ts"
echo 'export const c = 2;' > "$repo/src/Anichron.UI/src/shared/c.ts"
plan "$repo" >/dev/null
plan_check 'a file the scope left or that is gone is never split off' "$repo" '{split, estimate}' \
  '{"split":["src/shared/c.ts"],"estimate":{"total":250,"shards":[150,100]}}'

repo=$(fixture plan-no-scope)
with_packages "$repo"
mutants_baseline "$repo" "$(head_of "$repo")" src/shared/a.ts:300 src/shared/b.ts:300
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
echo 'export const b = 2;' > "$repo/src/Anichron.UI/src/shared/b.ts"
out=$(NODE_BIN=false plan "$repo"); status=$?
[ "$status" -ne 0 ] && pass '--plan fails when the scope check cannot run' \
  || fail '--plan fails when the scope check cannot run' 'a non-zero exit' "exit 0 with: $out"

repo=$(fixture plan-unseeded)
with_packages "$repo"
echo 'export const a = 2;' > "$repo/src/Anichron.UI/src/shared/a.ts"
out=$(plan "$repo" --pr 7)
plan_check 'with no baseline, one shard runs every mutant' "$repo" '{shards, split, estimate}' '{"shards":[{"shard":1}],"split":[],"estimate":null}'

repo=$(fixture plan-seeded)
with_packages "$repo"
mutants_baseline "$repo" '' src/shared/a.ts:300 src/shared/b.ts:100
mv "$(reports_of "$repo")/stryker-incremental.json" "$work/plan-seeded.baseline.json"
rm -r "$(reports_of "$repo")"
git -C "$repo" checkout -q -b topic
echo 'export const b = 2;' > "$repo/src/Anichron.UI/src/shared/b.ts"
commit_all "$repo" 'b'
pr_run "$repo" 50 2026-12-07T10:00:00Z 500 0123456789abcdef0123456789abcdef01234567 2026-12-07T09:00:00Z "$(cat "$work/plan-seeded.baseline.json")"
out=$(plan "$repo" --pr 7)
[[ "$out" == *"seeded the incremental baseline from the PR's run"* ]] \
  && pass '--plan seeds as a run does' || fail '--plan seeds as a run does' 'a seed from the PR' "$out"
file_is 'and leaves the seed for the shards' "$(reports_of "$repo")/stryker-incremental.json" "$(cat "$work/plan-seeded.baseline.json")"
plan_check 'a seed whose commit is unknown estimates from the merge-base' "$repo" '.estimate' '{"total":100,"shards":[100]}'

# A UI file of five lines, l1 to l5, with line <n> replaced by <text> when given.
five_lines() {
  local n
  for n in 1 2 3 4 5; do
    if [ "$n" = "${2-}" ]; then echo "$3"; else echo "export const l$n = $n;"; fi
  done > "$1"
}

# A repository <name> whose src/shared/<file> (a.ts by default) has five
# lines, measured with 10 mutants on line 2 (covered by test 0), 20 on line 4
# and 3 spanning lines 1-5. The file is committed unless <untracked> is given.
hunk_fixture() {
  local repo file="src/shared/${2:-a.ts}"
  repo=$(fixture "$1")
  with_packages "$repo"
  five_lines "$repo/src/Anichron.UI/$file"
  [ -n "${3-}" ] || commit_all "$repo" 'five lines'
  mutants_baseline "$repo" "$(head_of "$repo")" "$file:10:0::2" "$file:20:::4" "$file:3:::1-5"
  printf '%s' "$repo"
}

repo=$(hunk_fixture plan-hunk)
five_lines "$repo/src/Anichron.UI/src/shared/a.ts" 4 'export const l4 = 40;'
plan "$repo" >/dev/null
plan_check 'a changed line re-tests only the mutants on it' "$repo" '.estimate' '{"total":23,"shards":[23]}'

repo=$(hunk_fixture plan-trailing)
echo 'export const l6 = 6;' >> "$repo/src/Anichron.UI/src/shared/a.ts"
plan "$repo" >/dev/null
plan_check 'a line added after every mutant re-tests none' "$repo" '.estimate' '{"total":0,"shards":[0]}'

repo=$(hunk_fixture plan-insert)
sed -i.bak '2a\
export const added = 0;' "$repo/src/Anichron.UI/src/shared/a.ts" && rm "$repo/src/Anichron.UI/src/shared/a.ts.bak"
plan "$repo" >/dev/null
plan_check 'a line added inside a mutant re-tests only the mutants spanning it' "$repo" '.estimate' '{"total":3,"shards":[3]}'

repo=$(hunk_fixture plan-delete)
sed -i.bak '3d' "$repo/src/Anichron.UI/src/shared/a.ts" && rm "$repo/src/Anichron.UI/src/shared/a.ts.bak"
plan "$repo" >/dev/null
plan_check 'a deleted line re-tests the mutants on it and on the line its deletion ends on' "$repo" '.estimate' \
  '{"total":23,"shards":[23]}'

repo=$(hunk_fixture plan-hunk-tests)
five_lines "$repo/src/Anichron.UI/src/shared/a.ts" 4 'export const l4 = 40;'
echo 'export {}; // changed' > "$repo/src/Anichron.UI/src/shared/a.test.ts"
plan "$repo" >/dev/null
plan_check 'a changed file also re-tests the mutants a changed test covers' "$repo" '.estimate' '{"total":33,"shards":[33]}'

repo=$(hunk_fixture plan-untracked c.ts untracked)
five_lines "$repo/src/Anichron.UI/src/shared/c.ts" 2 'export const l2 = 20;'
plan "$repo" >/dev/null
plan_check 'an untracked file is diffed against the source it was measured on' "$repo" '.estimate' '{"total":13,"shards":[13]}'

repo=$(hunk_fixture plan-no-source)
jq '.files["src/shared/a.ts"] |= del(.source)' "$(reports_of "$repo")/stryker-incremental.json" > "$work/baseline.tmp" \
  && mv "$work/baseline.tmp" "$(reports_of "$repo")/stryker-incremental.json"
five_lines "$repo/src/Anichron.UI/src/shared/a.ts" 4 'export const l4 = 40;'
plan "$repo" >/dev/null
plan_check 'a changed file measured without its source re-tests every mutant' "$repo" '.estimate' '{"total":33,"shards":[33]}'

repo=$(hunk_fixture plan-reverted)
jq '.files["src/shared/a.ts"].source |= sub("l4 = 4"; "l4 = 40")' "$(reports_of "$repo")/stryker-incremental.json" \
  > "$work/baseline.tmp" && mv "$work/baseline.tmp" "$(reports_of "$repo")/stryker-incremental.json"
echo 'export const b = 2;' > "$repo/src/Anichron.UI/src/shared/b.ts"
plan "$repo" >/dev/null
plan_check 'a file unchanged since the ref but not since its source re-tests the mutants on its changed lines' "$repo" \
  '.estimate' '{"total":23,"shards":[23]}'

repo=$(fixture plan-all)
with_packages "$repo"
seeded=$(head_of "$repo")
echo '{"name":"ui"}' > "$repo/src/Anichron.UI/package.json"
commit_all "$repo" 'the setup moves on'
mutants_baseline "$repo" '' src/shared/a.ts:150 src/shared/b.ts:120 src/app/router.tsx:30
artifacts "$repo" 42 "$seeded" "$(cat "$(reports_of "$repo")/stryker-incremental.json")"
rm -r "$(reports_of "$repo")"
out=$(plan "$repo" --pr 0); status=$?
[ "$status" -eq 0 ] && [[ "$out" == *'2 shards'* ]] && [[ "$out" != *'stryker:'* ]] \
  && pass '--pr 0 plans a full run without running' || fail '--pr 0 plans a full run without running' 'exit 0, 2 shards, no run' "exit $status with: $out"
plan_check 'splits every mutant of master'\''s baseline, under any setup' "$repo" '{shards, split, estimate, full}' \
  '{"shards":[{"shard":1},{"shard":2}],"split":["src/app/router.tsx","src/shared/b.ts"],"estimate":{"total":300,"shards":[150,150]},"full":true}'
[ -z "$(ls "$(reports_of "$repo")" 2>/dev/null | grep stryker-incremental)" ] \
  && pass 'and hands the shards no seed' || fail 'and hands the shards no seed' 'no stryker-incremental.*' "$(ls "$(reports_of "$repo")")"

repo=$(fixture plan-all-unseeded)
with_packages "$repo"
ui="$repo/src/Anichron.UI"
seq 150 | sed 's/^/export const a/;s/$/ = 1;/' > "$ui/src/shared/a.ts"
seq 120 | sed 's/^/export const b/;s/$/ = 1;/' > "$ui/src/shared/b.ts"
seq 30 | sed 's/^/export const r/;s/$/ = 1;/' > "$ui/src/app/router.tsx"
seq 500 | sed 's/^/export const v/;s/$/ = 1;/' > "$ui/src/app/View.tsx"
commit_all "$repo" 'longer files'
plan "$repo" --pr 0 >/dev/null
plan_check 'with no baseline, a full plan splits the files in scope by their lines, estimating no re-tests' "$repo" '{shards, split, estimate, full}' \
  '{"shards":[{"shard":1},{"shard":2}],"split":["src/app/router.tsx","src/shared/b.ts"],"estimate":null,"full":true}'

repo=$(fixture plan-all-unseeded-short)
with_packages "$repo"
plan "$repo" --pr 0 >/dev/null
plan_check 'with no baseline, a full plan splits short files too: lines are no re-tests' "$repo" '{shards, full}' \
  '{"shards":[{"shard":1},{"shard":2}],"full":true}'

# A plan of <shards> shards splitting off <split...>, under the fixture's mutate list.
write_plan() {
  local file="$1" shards="$2"
  shift 2
  jq -n --argjson n "$shards" --argjson mutate "$config_mutate" --args \
    '{shards: [range(1; $n + 1) | {shard: .}], mutate: $mutate, split: $ARGS.positional}' "$@" > "$file"
}

shard() { invoke_script "$sharder" "$1" "$2" "$work/$(basename "$1").plan.json"; }

shard_check() {
  local label="$1" repo="$2" n="$3" want_status="$4" needle="$5" out status
  out=$(shard "$repo" "$n"); status=$?
  if [ "$status" -ne "$want_status" ]; then
    fail "$label" "exit $want_status" "exit $status with: $out"
  elif [[ "$out" != *"$needle"* ]]; then
    fail "$label" "output containing '$needle'" "$out"
  else
    pass "$label"
  fi
}

repo=$(fixture shard-two)
with_packages "$repo"
local_baseline "$repo" ''
write_plan "$work/shard-two.plan.json" 2 src/shared/b.ts src/app/router.tsx
shard_check 'shard 2 mutates exactly its files' "$repo" 2 0 $'stryker:run --mutate src/shared/b.ts,src/app/router.tsx'
[[ "$(shard "$repo" 2)" == *discarding* ]] && fail 'and keeps a baseline whose commit is unknown' 'no discard' 'discarded' \
  || pass 'and keeps a baseline whose commit is unknown'
file_is 'its run is the file to upload' "$(reports_of "$repo")/stryker-incremental.json" '{"from":"run"}'
file_is 'measured on HEAD' "$(reports_of "$repo")/stryker-incremental.commit" "$(head_of "$repo")"
file_is 'under HEAD'\''s setup' "$(reports_of "$repo")/stryker-incremental.setup" "$(fingerprint_of "$repo")"

repo=$(fixture shard-one)
with_packages "$repo"
local_baseline "$repo" "$(head_of "$repo")"
write_plan "$work/shard-one.plan.json" 2 src/shared/b.ts src/app/router.tsx
shard_check 'shard 1 mutates the configured list without shard 2'\''s files' "$repo" 1 0 \
  'stryker:run --mutate src/**/*.ts,src/app/router.tsx,!src/**/*.test.ts,!src/**/*.d.ts,!src/i18n/locales/**,!src/shared/b.ts,!src/app/router.tsx'

repo=$(fixture shard-single)
with_packages "$repo"
local_baseline "$repo" "$(head_of "$repo")"
write_plan "$work/shard-single.plan.json" 1
out=$(shard "$repo" 1)
[ "$out" = 'stryker:run' ] && pass 'a single shard is a plain run' || fail 'a single shard is a plain run' 'stryker:run' "$out"

repo=$(fixture shard-drift)
seeded=$(head_of "$repo")
seeded_setup=$(fingerprint_of "$repo")
with_packages "$repo"
echo '{"name":"ui"}' > "$repo/src/Anichron.UI/package.json"
commit_all "$repo" 'the setup moves on'
local_baseline "$repo" "$seeded"
write_plan "$work/shard-drift.plan.json" 2 src/shared/b.ts
shard_check 'a shard from a seed under another setup' "$repo" 2 0 'the measurement setup changed'
file_is 'records the seed'\''s commit' "$(reports_of "$repo")/stryker-incremental.commit" "$seeded"
file_is 'and the seed'\''s setup' "$(reports_of "$repo")/stryker-incremental.setup" "$seeded_setup"

repo=$(fixture shard-full)
seeded=$(head_of "$repo")
with_packages "$repo"
echo '{"name":"ui"}' > "$repo/src/Anichron.UI/package.json"
commit_all "$repo" 'the setup moves on'
local_baseline "$repo" "$seeded"
write_plan "$work/shard-full.plan.json" 2 src/shared/b.ts
jq '.full = true' "$work/shard-full.plan.json" > "$work/plan.tmp" && mv "$work/plan.tmp" "$work/shard-full.plan.json"
out=$(shard "$repo" 2); status=$?
[ "$status" -eq 0 ] && [ "$out" = 'stryker:run --force --mutate src/shared/b.ts' ] \
  && pass 'a shard of a full plan runs every mutant of its files' \
  || fail 'a shard of a full plan runs every mutant of its files' 'exit 0 with: stryker:run --force --mutate src/shared/b.ts' "exit $status with: $out"
file_is 'measured on HEAD, whatever baseline was left' "$(reports_of "$repo")/stryker-incremental.commit" "$(head_of "$repo")"
file_is 'under HEAD'\''s setup' "$(reports_of "$repo")/stryker-incremental.setup" "$(fingerprint_of "$repo")"

repo=$(fixture shard-wrote-nothing)
with_packages "$repo"
local_baseline "$repo" "$(head_of "$repo")"
write_plan "$work/shard-wrote-nothing.plan.json" 2 src/shared/b.ts
PNPM_WRITES=0 PNPM_STATUS=1 shard_check 'a shard whose run writes no baseline' "$repo" 2 1 'stryker:'
file_is 'leaves no file to upload' "$(reports_of "$repo")/stryker-incremental.json" '<missing>'
file_is 'nor the plan'\''s commit' "$(reports_of "$repo")/stryker-incremental.commit" '<missing>'

repo=$(fixture shard-below-threshold)
with_packages "$repo"
local_baseline "$repo" "$(head_of "$repo")"
write_plan "$work/shard-below-threshold.plan.json" 2 src/shared/b.ts
PNPM_STATUS=2 shard_check 'a shard whose run writes its file but misses the threshold passes, for the merge to judge' \
  "$repo" 2 0 'the merge of the shards decides the gate'

refused() {
  local label="$1" needle="$2" repo out status
  shift 2
  refusals=$((refusals + 1))
  repo=$(fixture "shard-refused-$refusals")
  with_packages "$repo"
  local_baseline "$repo" "$(head_of "$repo")"
  write_plan "$work/$(basename "$repo").plan.json" 2 "$@"
  out=$(shard "$repo" 2); status=$?
  if [ "$status" -eq 1 ] && [[ "$out" == *"$needle"* ]] && [[ "$out" != *'stryker:'* ]]; then
    pass "$label"
  else
    fail "$label" "exit 1 with '$needle', no run" "exit $status with: $out"
  fi
}
refusals=0
refused 'a shard refuses a glob' 'src/shared/*.ts' 'src/shared/*.ts'
refused 'a shard refuses a line range' 'src/shared/b.ts:1-3' 'src/shared/b.ts:1-3'
refused 'a shard refuses an exclusion' '!src/shared/b.ts' '!src/shared/b.ts'
refused 'a shard refuses a comma' 'src/shared/a.ts,src/shared/b.ts' 'src/shared/a.ts,src/shared/b.ts'
refused 'a shard refuses a path out of the UI' '../README.md' '../README.md'
refused 'a shard refuses an extglob' '@(b|c).ts' '@(b|c).ts'
refused 'a shard refuses a missing file' 'src/shared/gone.ts' 'src/shared/gone.ts'
refused 'a shard refuses a file the mutate list leaves out' 'src/app/View.tsx' 'src/app/View.tsx'
refused 'a shard refuses a plan of two shards with no file split off' 'no file'

repo=$(fixture shard-comma-config)
with_packages "$repo"
local_baseline "$repo" "$(head_of "$repo")"
echo '{ "mutate": ["src/**/*.{ts,tsx}"] }' > "$repo/src/Anichron.UI/stryker.config.json"
jq -n '{shards: [{shard: 1}, {shard: 2}], mutate: ["src/**/*.{ts,tsx}"], split: ["src/shared/b.ts"]}' > "$work/shard-comma-config.plan.json"
shard_check 'a shard refuses a mutate entry with a comma' "$repo" 1 1 'src/**/*.{ts,tsx}'

repo=$(fixture shard-other-config)
with_packages "$repo"
local_baseline "$repo" "$(head_of "$repo")"
write_plan "$work/shard-other-config.plan.json" 2 src/shared/b.ts
jq '.mutate = ["src/**/*.ts"]' "$work/shard-other-config.plan.json" > "$work/plan.tmp" && mv "$work/plan.tmp" "$work/shard-other-config.plan.json"
shard_check 'a shard refuses a plan made under another mutate list' "$repo" 1 1 'mutate list'

repo=$(fixture shard-index)
with_packages "$repo"
write_plan "$work/shard-index.plan.json" 2 src/shared/b.ts
shard_check 'a shard the plan does not list is refused' "$repo" 3 1 'shard 3'

if [ "$failures" -gt 0 ]; then
  echo "$failures failure(s)"
  exit 1
fi
echo 'all passed'
