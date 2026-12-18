#!/usr/bin/env bash
# Tests for the UI mutation glue: ui-mutation-stryker.sh, and the
# ui-mutation-changed.sh and ui-mutation-shard.sh that call it.
# Run: scripts/ui-mutation-stryker.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
failures=0
work=$(mktemp -d "${TMPDIR:-/tmp}/ui-mutation-stryker-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }

# A checkout holding the real scripts beside a tools.sh that builds nothing and
# a with-lock.sh that runs its command; dotnet plays the tool, printing
# $work/planned for a command and exiting $work/ran-status for its -ran, and
# pnpm plays StrykerJS, exiting $work/stryker-status. Both log their calls.
repo="$work/repo"
mkdir -p "$repo/scripts" "$repo/src/Anichron.UI" "$work/bin"
cp "$here/ui-mutation-stryker.sh" "$here/ui-mutation-changed.sh" "$here/ui-mutation-shard.sh" "$repo/scripts/"
cat >"$repo/scripts/tools.sh" <<EOF
#!/usr/bin/env bash
[ "\$1" = --build ] && { mkdir -p "$work/tools/bin/Anichron.Tools/debug"; echo "$work/tools/bin/Anichron.Tools/debug/Anichron.Tools.dll"; exit 0; }
printf '%s\n' "\$*" >"$work/tools.log"
EOF
printf '#!/usr/bin/env bash\nshift\nexec "$@"\n' >"$repo/scripts/with-lock.sh"
printf '{ "tempDirName": "stryker-tmp" }\n' >"$repo/src/Anichron.UI/stryker.config.json"
cat >"$work/bin/dotnet" <<EOF
#!/usr/bin/env bash
printf '%s\n' "\$*" >>"$work/dotnet.log"
case "\$3" in
  *-ran) exit "\$(cat "$work/ran-status")" ;;
  *) cat "$work/planned" ;;
esac
EOF
cat >"$work/bin/pnpm" <<EOF
#!/usr/bin/env bash
[ ! -e stryker-tmp ] || { echo 'the sandboxes were left' >&2; exit 9; }
printf '%s\n' "\$@" >"$work/stryker.args"
exit "\$(cat "$work/stryker-status")"
EOF
chmod +x "$repo/scripts/"*.sh "$work/bin/"*

# run <planned> <stryker status> <ran status> <argument>...: runs the script as
# `changed <argument>...` and sets out and status.
run() {
  printf '%s' "$1" >"$work/planned"
  echo "$2" >"$work/stryker-status"
  echo "$3" >"$work/ran-status"
  shift 3
  rm -f "$work/dotnet.log" "$work/stryker.args"
  mkdir -p "$repo/src/Anichron.UI/stryker-tmp"
  out=$(PATH="$work/bin:$PATH" "$repo/scripts/ui-mutation-stryker.sh" changed "$@" 2>&1); status=$?
}

expect() {
  local label="$1" want="$2" actual="$3"
  if [ "$actual" = "$want" ]; then pass "$label"; else fail "$label" "$want" "$actual"; fi
}

echo 'ui-mutation-stryker.sh, ui-mutation-changed.sh, ui-mutation-shard.sh'

run '' 0 0 --base base
expect 'nothing planned exits 0 without StrykerJS' '0 no-stryker' "$status $([ -e "$work/stryker.args" ] && echo ran || echo no-stryker)"
expect 'nothing planned asks the tool once' 'Anichron.Tools.dll ui-mutation changed --base base' "$(sed 's|^.*/debug/||' "$work/dotnet.log")"

run $'--force\n' 0 0 --all --print
expect 'printed arguments pass through without StrykerJS' '0 --force no-stryker' \
  "$status $out $([ -e "$work/stryker.args" ] && echo ran || echo no-stryker)"

run $'run\n--mutate\nsrc/a b.ts\n' 0 0 --pr 7
expect 'StrykerJS runs with exactly the lines after run' $'exec\nstryker\nrun\n--mutate\nsrc/a b.ts' "$(cat "$work/stryker.args")"
expect 'the sandboxes are cleared first' 'absent' "$([ -e "$repo/src/Anichron.UI/stryker-tmp" ] && echo present || echo absent)"

run $'run\n' 0 0 --pr 7
expect 'a run with no arguments passes StrykerJS none' $'exec\nstryker\nrun' "$(cat "$work/stryker.args")"

run $'run\n' 3 0 --pr 7
expect 'StrykerJS'\''s status and the arguments go to the -ran command' \
  'Anichron.Tools.dll ui-mutation changed-ran 3 --pr 7' "$(tail -n 1 "$work/dotnet.log" | sed 's|^.*/debug/||')"

run $'run\n' 0 5 --pr 7
expect 'the -ran command'\''s exit code is the script'\''s' 5 "$status"

for mode in setup fingerprint artifacts; do
  rm -f "$work/tools.log"
  PATH="$work/bin:$PATH" "$repo/scripts/ui-mutation-changed.sh" "--$mode" --pr 7 >/dev/null
  expect "changed.sh --$mode asks the tool" "ui-mutation $mode --pr 7" "$(cat "$work/tools.log" 2>/dev/null)"
done

printf 'run\n' >"$work/planned"; echo 0 >"$work/ran-status"; rm -f "$work/dotnet.log"
PATH="$work/bin:$PATH" "$repo/scripts/ui-mutation-changed.sh" --all >/dev/null 2>&1
expect 'changed.sh runs the changed command' 'Anichron.Tools.dll ui-mutation changed --all' "$(head -n 1 "$work/dotnet.log" | sed 's|^.*/debug/||')"

rm -f "$work/dotnet.log"
PATH="$work/bin:$PATH" "$repo/scripts/ui-mutation-shard.sh" 2 plan.json >/dev/null 2>&1
expect 'shard.sh runs the shard command' 'Anichron.Tools.dll ui-mutation shard 2 plan.json' "$(head -n 1 "$work/dotnet.log" | sed 's|^.*/debug/||')"

out=$(PATH="$work/bin:$PATH" "$repo/scripts/ui-mutation-shard.sh" 2 2>&1); status=$?
expect 'shard.sh takes a shard and a plan' '2 usage: scripts/ui-mutation-shard.sh <shard> <plan>' "$status $out"

if [ "$failures" -gt 0 ]; then
  echo "$failures failure(s)"
  exit 1
fi
echo 'all passed'
