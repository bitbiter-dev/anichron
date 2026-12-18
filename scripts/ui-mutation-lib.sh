#!/usr/bin/env bash
# Sourced, with $here set, by the UI mutation runners (ui-mutation-guard.sh
# names them). Holds the UI's paths, the measurement setup, the scope
# check, the baseline's seed and the Stryker run that records what it
# measured. It passes StrykerJS no flag of its own.

root=$(git rev-parse --show-toplevel)
ui="$root/src/Anichron.UI"
baseline="$ui/reports/stryker-incremental.json"
commit_file="$ui/reports/stryker-incremental.commit"
setup_file="$ui/reports/stryker-incremental.setup"
setup=(src/Anichron.UI/stryker.config.json src/Anichron.UI/vite.config.ts src/Anichron.UI/package.json src/Anichron.UI/pnpm-lock.yaml)
cd "$root" || exit 2

fingerprint() { git ls-tree "$1" -- "${setup[@]}" | git hash-object --stdin; }

refuse() { echo "$1" >&2; exit 1; }

# The UI files under <path>... changed since <ref>, relative to the UI.
changed_since() {
  local ref="$1"
  shift
  {
    git diff --name-only "$ref" -- "$@"
    git ls-files --others --exclude-standard -- "$@"
  } | sed 's#^src/Anichron.UI/##' | sort -u
}

# Prints each argument the config's mutate list leaves out.
out_of_scope() {
  [ "$#" -gt 0 ] || return 0
  # shellcheck disable=SC2154
  (cd "$ui" && pnpm exec node "$here/ui-mutation-scope.mjs" "$@")
}

json_lines() { jq -R . | jq -sc 'map(select(. != ""))'; }

# Sets commit to the baseline's recorded commit when this checkout has it, else empty.
known_commit() {
  commit=$(cat "$commit_file" 2>/dev/null || true)
  if [ -n "$commit" ] && ! git cat-file -e "$commit^{commit}" 2>/dev/null; then
    commit=''
  fi
}

# Sets merge_base to the merge-base of $base and HEAD, or exits 2.
find_merge_base() {
  # shellcheck disable=SC2034,SC2154
  if ! merge_base=$(git merge-base "$base" HEAD 2>/dev/null); then
    echo "cannot find a merge-base with '$base'; fetch it or pass --base <ref>" >&2
    exit 2
  fi
}

# Keeps a local baseline whose commit is known; otherwise seeds one, from pull
# request $pr's run when $pr is set, else from master, and says where from.
# Sets commit to the commit the baseline was measured on, or empty.
seed_baseline() {
  local seeded source
  commit=''
  if [ -f "$baseline" ]; then
    known_commit
    if [ -z "$commit" ]; then
      echo "discarding the local baseline; the commit it was measured on is unknown"
      rm -f "$ui"/reports/stryker-incremental.*
    fi
  fi
  [ ! -f "$baseline" ] || return 0

  seeded=$("$here/ui-mutation-seed.sh" ${pr:+--pr "$pr"}) || seeded=''
  if [ -n "$pr" ]; then
    read -r source commit <<<"$seeded"
  else
    source=master commit=$seeded
  fi
  if [ -z "$seeded" ]; then
    commit=''
    echo "no incremental baseline from master; every mutant runs"
  elif [ "$source" = pr ] && [ -z "$commit" ]; then
    echo "seeded the incremental baseline from the PR's run, measured under this setup on a commit this checkout lacks"
  elif [ "$source" = pr ]; then
    echo "seeded the incremental baseline from the PR's run at $commit"
  elif [ "$source" = setup ]; then
    echo "the PR's run was measured under another setup; seeded the incremental baseline from master's artifact at $commit"
  elif [ "$source" = weekly ]; then
    echo "the PR's run predates the weekly full run; seeded the incremental baseline from master's artifact at $commit"
  elif [ "$source" = unchecked ]; then
    echo "the PR's run cannot be checked or fetched; seeded the incremental baseline from master's artifact at $commit"
  else
    echo "seeded the incremental baseline from master's artifact at $commit"
  fi
}

# Sets drift to the setup files changed since $commit, and says so.
note_drift() {
  drift=''
  [ -n "$commit" ] || return 0
  drift=$(changed_since "$commit" "${setup[@]}")
  if [ -n "$drift" ]; then
    echo "the measurement setup changed since the baseline's commit: $(tr '\n' ' ' <<<"$drift" | sed 's/ $//'); incremental here, the master push re-measures every mutant"
  fi
}

# Runs StrykerJS with "$@" under the heavy lock, after clearing sandboxes an
# aborted run left behind (its static-leaks reporter exits mid-run). A run
# that writes the baseline records HEAD and its setup; the seed's commit and
# setup when the setup drifted since the seed ($drift); nothing when the setup
# differs from HEAD. Sets status to Stryker's, and written to true when it
# wrote the baseline.
run_stryker() {
  stamp=$(mktemp "${TMPDIR:-/tmp}/ui-mutation-stamp.XXXXXXXX")
  trap 'rm -f "$stamp"' EXIT
  touch -t 197001010001 "$stamp"
  [ ! -f "$baseline" ] || touch -t 197001010000 "$baseline"

  status=0
  # shellcheck disable=SC2034
  (
    cd "$ui"
    "$here/with-lock.sh" heavy sh -c 'rm -rf "$1" && shift && exec "$@"' sh \
      "$(jq -r '.tempDirName // ".stryker-tmp"' stryker.config.json)" \
      pnpm exec stryker run "$@"
  ) || status=$?

  written=false
  [ "$baseline" -nt "$stamp" ] || return 0
  # shellcheck disable=SC2034
  written=true
  if [ -n "$(git status --porcelain -- "${setup[@]}")" ]; then
    rm -f "$commit_file" "$setup_file"
  elif [ -n "$drift" ]; then
    echo "$commit" >"$commit_file"
    fingerprint "$commit" >"$setup_file"
  else
    git rev-parse HEAD >"$commit_file"
    fingerprint HEAD >"$setup_file"
  fi
}
