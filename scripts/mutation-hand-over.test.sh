#!/usr/bin/env bash
# Tests for mutation-hand-over.sh through its two callers: whether a run stays
# here or goes to the clone's runner. Run: scripts/mutation-hand-over.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
work=$(mktemp -d "${TMPDIR:-/tmp}/mutation-hand-over-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT
export GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_NOSYSTEM=1
unset ANICHRON_MUTATION_HERE

runner="$work/a runner"
printf '#!/usr/bin/env bash\nprintf "runner"; printf " <%%s>" "$@"; echo; exit 4\n' >"$runner"
chmod +x "$runner"

# Has the run done here, once: a second call is the loop it must not start.
back="$work/back"
cat >"$back" <<'EOF'
#!/usr/bin/env bash
[ ! -e "$0.called" ] || { echo 'called again'; exit 9; }
: >"$0.called"
exec "scripts/$script" "$@"
EOF
chmod +x "$back"

run_in() { (cd "$1" && shift && "scripts/$script" "$@"); }
run() { run_in "$repo" "$@"; }
run_in_place() { (export ANICHRON_MUTATION_HERE=1; run "$@"); }

# hands_over <script> <its key> <the other script's key> <how the tool gets its name>
hands_over() {
  export script="$1"
  local key="$2" other="$3" tool="$4"
  repo="$work/$script-repo"
  git init -q "$repo"
  mkdir -p "$repo/scripts"
  cp "$here/$script" "$here/mutation-hand-over.sh" "$repo/scripts/"
  printf '#!/usr/bin/env bash\nprintf "tool"; printf " <%%s>" "$@"; echo; exit 3\n' >"$repo/scripts/tools.sh"
  chmod +x "$repo/scripts/tools.sh"

  echo "$script"

  assert_output 'no runner: the tool runs here' 3 "tool $tool <--all>" run --all
  git -C "$repo" config "$other" "$runner"
  assert_output "the other script's runner is not this one's" 3 "tool $tool <--all>" run --all

  git -C "$repo" config "$key" "$runner"
  assert_output "a runner gets the arguments unchanged, and its status is the run's" 4 'runner <--base> <a b> <src/A.cs>' run --base 'a b' src/A.cs
  assert_output '--print stays here' 3 "tool $tool <--all> <--print>" run --all --print
  assert_output '--matrix stays here' 3 "tool $tool <--matrix>" run --matrix
  assert_exit '--help stays here' 0 "Usage: scripts/$script" run --help
  assert_output 'a run kept here does not go to the runner' 3 "tool $tool <--all>" run_in_place --all
  git -C "$repo" config "$key" "$back"
  assert_output 'a runner can have the run done here' 3 "tool $tool <--all>" run --all
  rm -f "$back.called"
  git -C "$repo" config "$key" "$runner"

  git -C "$repo" -c user.name=mira -c user.email=mira@example.com commit -q --allow-empty -m base
  git -C "$repo" worktree add -q "$work/$script-other"
  cp -R "$repo/scripts" "$work/$script-other/"
  assert_output 'every worktree of the clone uses the runner' 4 'runner <--all>' run_in "$work/$script-other" --all

  git -C "$repo" config "$key" "$work/gone"
  assert_exit 'a missing runner fails the run' 127 "$work/gone" run --all
  : >"$work/gone"
  assert_exit 'a runner that cannot start fails the run' 126 "$work/gone" run --all
  rm "$work/gone"

  git -C "$repo" config "$key" '~nosuchuser/run'
  assert_exit 'an unreadable setting fails the run' 1 "cannot read $key" run --all
  assert_output '--print does not read the setting' 3 "tool $tool <--print>" run --print
  git -C "$repo" config "$key" ''
  assert_output 'an empty setting is none' 3 "tool $tool <--all>" run --all
}

hands_over mutation-changed.sh anichron.mutationRunner anichron.uiMutationRunner '<mutation-changed>'
hands_over ui-mutation-changed.sh anichron.uiMutationRunner anichron.mutationRunner '<ui-mutation> <changed>'

finish_tests
