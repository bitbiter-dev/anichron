#!/usr/bin/env bash
# Tests for ui-mutation-guard.sh. Run: scripts/verify.sh script-tests scripts/ui-mutation-guard.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/ui-mutation-guard.sh"
work=$(mktemp -d "${TMPDIR:-/tmp}/ui-mutation-guard-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT

# A minimal repository that satisfies every rule.
tree() {
  rm -rf "$work/repo"
  local ui="$work/repo/src/Anichron.UI"
  mkdir -p "$ui/src/app" "$work/repo/docs/adr" "$work/repo/.github/workflows" "$work/repo/scripts"
  cat >"$ui/stryker.config.json" <<'JSON'
{ "testRunner": "vitest-killer-first", "incremental": true, "mutate": ["src/**/*.ts", "src/app/router.tsx", "!src/**/*.test.ts"],
  "thresholds": { "high": 100, "low": 100, "break": 100 },
  "plugins": ["@stryker-mutator/vitest-runner", "./stryker/killer-first.ts", "./stryker/static-leaks.ts"],
  "killerFirst": { "hints": "reports/ui-mutation-killers.json" }, "reporters": ["static-leaks", "json"],
  "vitest": { "related": false, "configFile": "stryker/vitest.config.ts" } }
JSON
  mkdir -p "$ui/stryker"
  cp "$here/../src/Anichron.UI/stryker/killer-first.ts" "$ui/stryker/killer-first.ts"
  cp "$here/../src/Anichron.UI/stryker/vitest.config.ts" "$ui/stryker/vitest.config.ts"
  printf '{ "scripts": { "mutate": "stryker run" } }\n' >"$ui/package.json"
  printf '| `src/app/router.tsx` | back |\n| `!src/**/*.test.ts` | tests |\n| `src/app/clock.ts` | equivalent |\n' \
    >"$work/repo/docs/adr/0014-ui.md"
  printf '// Stryker disable next-line all\nexport const tick = 1;\n' >"$ui/src/app/clock.ts"
  printf 'jobs:\n  ui:\n    steps:\n      - run: scripts/ui-mutation-changed.sh --base origin/master\n' \
    >"$work/repo/.github/workflows/ci.yml"
  cp "$here/ui-mutation-changed.sh" "$work/repo/scripts/ui-mutation-changed.sh"
  mkdir -p "$work/repo/$tool"
  cp "$here/../$tool/"*.cs "$work/repo/$tool/"
}

tool=src/Anichron.Tools/UiMutation
arguments="$tool/StrykerArguments.cs"

# edit <path> <sed>: edits the copy of the real runner at <path>, and fails the test run when
# the edit matches nothing.
edit() {
  local file="$work/repo/$1" before
  before=$(cat "$file")
  sed -i.bak "$2" "$file"
  rm -f "$file.bak"
  [ "$(cat "$file")" != "$before" ] || fail "edit $2" "it changes $1" 'it matched nothing'
}

# A split workflow that plans as the real one does, and <caller> calling it with <with...> lines.
split_called() {
  local caller="$1"
  shift
  printf 'jobs:\n  plan:\n    steps:\n      - run: %s\n' \
    'scripts/tools.sh ui-mutation plan --base "origin/$BASE" --pr "$PR" "$PLAN"' \
    >"$work/repo/.github/workflows/ui-mutation-split.yml"
  { printf 'jobs:\n  ui:\n    uses: ./.github/workflows/ui-mutation-split.yml\n'
    [ "$#" -eq 0 ] || printf '    with:\n'
    for line in "$@"; do printf '      %s\n' "$line"; done
    printf '  later:\n    runs-on: ubuntu-latest\n'
  } >>"$work/repo/.github/workflows/$caller"
}

check() { assert_exit "$1" "$2" "$3" "$script" "$work/repo"; }

echo 'ui-mutation-guard.sh'

tree
check 'a conforming setup passes, with the real runners: the tool'\''s --mutate and --force' \
  0 'matches its rules'

tree
sed -i.bak 's/"vitest-killer-first"/"vitest"/' "$work/repo/src/Anichron.UI/stryker.config.json"
check 'the vitest runner unwrapped fails' 1 'testRunner is "vitest", must be "vitest-killer-first"'

tree
sed -i.bak 's#"@stryker-mutator/vitest-runner", ##' "$work/repo/src/Anichron.UI/stryker.config.json"
check 'the vitest runner unloaded fails' 1 'the killer-first runner is not loaded'

tree
sed -i.bak 's#"./stryker/killer-first.ts", ##' "$work/repo/src/Anichron.UI/stryker.config.json"
check 'the killer-first plugin unloaded fails' 1 'the killer-first runner is not loaded'

tree
sed -i.bak 's#"killerFirst": { "hints": "reports/ui-mutation-killers.json" }, ##' "$work/repo/src/Anichron.UI/stryker.config.json"
check 'no hints file fails' 1 'the killer-first runner is not loaded'

tree
sed -i.bak "s#plugin.name === 'vitest'#plugin.name === 'jest'#" "$work/repo/src/Anichron.UI/stryker/killer-first.ts"
check 'a wrapper of another runner fails' 1 'the killer-first runner is not loaded'

tree
sed -i.bak "s#from '@stryker-mutator/vitest-runner'#from './other-runner.ts'#" "$work/repo/src/Anichron.UI/stryker/killer-first.ts"
check 'a wrapper of another package fails' 1 'the killer-first runner is not loaded'

tree
rm "$work/repo/src/Anichron.UI/stryker/killer-first.ts"
check 'a missing wrapper fails' 1 'the killer-first runner is not loaded'

kept='vitest.configFile is not stryker/vitest.config.ts with the kept-threads pool and the bail runner'

tree
sed -i.bak 's#, "configFile": "stryker/vitest.config.ts"##' "$work/repo/src/Anichron.UI/stryker.config.json"
check 'no Vitest config file fails' 1 "$kept"

tree
edit src/Anichron.UI/stryker/vitest.config.ts "s#pool: keptThreads()#pool: 'threads'#"
check 'a config on fresh thread workers fails' 1 "$kept"

tree
edit src/Anichron.UI/stryker/vitest.config.ts "s#runner: './stryker/bail-runner.ts',##"
check 'a config without the bail runner fails' 1 "$kept"

tree
rm "$work/repo/src/Anichron.UI/stryker/vitest.config.ts"
check 'a missing config fails' 1 "$kept"

tree
sed -i.bak 's/"break": 100/"break": 90/' "$work/repo/src/Anichron.UI/stryker.config.json"
check 'a threshold below 100 fails' 1 'thresholds.break is 90'

tree
sed -i.bak 's/"static-leaks", "json"/"json"/' "$work/repo/src/Anichron.UI/stryker.config.json"
check 'a missing static-leaks reporter fails' 1 'static-leaks reporter is not loaded'

tree
sed -i.bak 's#, "./stryker/static-leaks.ts"##' "$work/repo/src/Anichron.UI/stryker.config.json"
check 'an unloaded static-leaks plugin fails' 1 'static-leaks reporter is not loaded'

tree
sed -i.bak 's/"incremental": true/"incremental": false/' "$work/repo/src/Anichron.UI/stryker.config.json"
check 'incremental mode off fails' 1 'incremental is off'

tree
sed -i.bak 's/"testRunner"/"ignoreStatic": true, "testRunner"/' "$work/repo/src/Anichron.UI/stryker.config.json"
check 'ignoreStatic fails' 1 'ignoreStatic is set'

tree
sed -i.bak 's#"src/\*\*/\*.ts", ##' "$work/repo/src/Anichron.UI/stryker.config.json"
check 'a mutate list that does not start from the logic files fails' 1 'must start with "src/**/*.ts"'

tree
sed -i.bak 's#"!src/\*\*/\*.test.ts"#"!src/**/*.test.ts", "!src/shared/**"#' "$work/repo/src/Anichron.UI/stryker.config.json"
check 'an exclusion the ADR does not name fails' 1 'mutate entry !src/shared/** is not named in ADR 0014'

tree
sed -i.bak 's#"src/app/router.tsx"#"src/app/Page.tsx"#' "$work/repo/src/Anichron.UI/stryker.config.json"
check 'a view brought back into scope that the ADR does not name fails' 1 'mutate entry src/app/Page.tsx'

tree
printf '      - run: pnpm exec stryker run --incremental\n' >>"$work/repo/.github/workflows/ci.yml"
check 'a measurement flag in a workflow fails' 1 '.github/workflows/ci.yml: passes a StrykerJS flag'

tree
printf '{ "scripts": { "mutate": "stryker run --ignoreStatic" } }\n' >"$work/repo/src/Anichron.UI/package.json"
check 'a measurement flag in a package script fails' 1 'src/Anichron.UI/package.json: passes a StrykerJS flag'

tree
printf '#!/usr/bin/env bash\nstryker run -m src/a.ts\n' >"$work/repo/scripts/other.sh"
check '--mutate in a script fails' 1 'scripts/other.sh: passes a StrykerJS flag'

tree
edit "$arguments" 's/all ? \["--force"\]/all ? ["--force", "--ignoreStatic"]/'
check 'a measurement flag in a run'\''s arguments fails' 1 "$arguments: passes a StrykerJS flag"

tree
edit "$arguments" 's/arguments.AddRange(\["--mutate"/arguments.AddRange(["--incremental", "--mutate"/'
check 'a measurement flag added to a shard'\''s arguments fails' 1 "$arguments: passes a StrykerJS flag"

tree
edit "$tool/UiScripts.cs" 's/"stryker", "run", \.\. arguments/"stryker", "run", "--mutate", "src\/app\/a.ts", .. arguments/'
check '--mutate in the tool'\''s StrykerJS call fails' 1 "$tool/UiScripts.cs: passes a StrykerJS flag"

tree
printf 'internal static class Extra\n{\n    public static string[] Mutate => ["--mutate", "src/app/a.ts"];\n}\n' >"$work/repo/$tool/Extra.cs"
check '--mutate in another file of the tool fails, a new one included' 1 "$tool/Extra.cs: passes a StrykerJS flag"

tree
printf 'internal static class Extra\n{\n    public static string[] All => ["--force"];\n}\n' >"$work/repo/$tool/Extra.cs"
check '--force in another file of the tool fails' 1 "$tool/Extra.cs: passes --force"

tree
edit "$arguments" 's/all ? \["--force"\]/all ? ["--force,--ignoreStatic"]/'
check 'a measurement flag after a comma fails' 1 "$arguments: passes a StrykerJS flag"

tree
edit "$arguments" '/List<string> arguments = /a\
        arguments.Add(\
            "--coverageAnalysis=all");'
check 'a measurement flag on its own line fails' 1 "$arguments: passes a StrykerJS flag"

tree
printf '#!/usr/bin/env bash\nflags=(--testFiles x)\nexec "$here/tools.sh" ui-mutation changed "$@"\n' >"$work/repo/scripts/ui-mutation-more.sh"
check 'a script calling the tool is a runner, read whole' 1 'scripts/ui-mutation-more.sh: passes a StrykerJS flag'

tree
edit "$arguments" '1a\
// --ignoreStatic is set in stryker.config.json, never here.'
check 'a C# comment naming a measurement flag passes' 0 'matches its rules'

tree
edit scripts/ui-mutation-changed.sh '2a\
# --ignoreStatic is set in stryker.config.json, never here.'
check 'a comment naming a measurement flag passes' 0 'matches its rules'

tree
printf '      - run: pnpm exec stryker run --mutate src/a.ts\n' >>"$work/repo/.github/workflows/ci.yml"
check '--mutate in a workflow still fails' 1 '.github/workflows/ci.yml: passes a StrykerJS flag'

tree
printf '#!/usr/bin/env bash\nargs=(--mutate src/x.ts --incremental false)\npnpm exec stryker run "${args[@]}"\n' >"$work/repo/scripts/other.sh"
check 'a flag built in an array and passed on another line fails' 1 'scripts/other.sh: passes a StrykerJS flag'

tree
printf '      - run: |\n          args=(--force)\n          cd src/Anichron.UI && pnpm mutate "${args[@]}"\n' >>"$work/repo/.github/workflows/ci.yml"
check '--force built in a workflow step and passed on another line fails' 1 '.github/workflows/ci.yml: passes --force'

tree
printf '#!/usr/bin/env bash\nargs=(-m "**/x.cs")\nscripts/stryker-sweep.sh "${args[@]}"\n' >"$work/repo/scripts/net.sh"
check 'a Stryker.NET caller'"'"'s -m passes' 0 'matches its rules'

tree
printf '#!/usr/bin/env bash\nnpx @stryker-mutator/core run --incremental false\n' >"$work/repo/scripts/other.sh"
check 'a flag on a line naming stryker fails, whatever runs it' 1 'scripts/other.sh: passes a StrykerJS flag'

tree
printf '#!/usr/bin/env bash\na=(--incremental false)\nnode node_modules/@stryker-mutator/core/bin/stryker.js run "${a[@]}"\n' >"$work/repo/scripts/other.sh"
check 'a flag passed on another line to the StrykerJS package fails' 1 'scripts/other.sh: passes a StrykerJS flag'

tree
mkdir -p "$work/repo/.husky"
printf '{ "tasks": [ {\n  "command": "pnpm",\n  "args": ["exec", "stryker", "run", "--incremental"]\n} ] }\n' >"$work/repo/.husky/task-runner.json"
check 'a measurement flag in a hook task'"'"'s args fails' 1 '.husky/task-runner.json: passes a StrykerJS flag'

tree
edit scripts/ui-mutation-changed.sh 's/ui-mutation changed "$@"/ui-mutation changed --ignoreStatic "$@"/'
check 'every runner is read whole, though it names no stryker run' 1 'scripts/ui-mutation-changed.sh: passes a StrykerJS flag'

tree
printf '#!/usr/bin/env bash\npnpm exec stryker run --force\n' >"$work/repo/scripts/other.sh"
check '--force outside the tool fails' 1 'scripts/other.sh: passes --force'

tree
printf '      - run: cd src/Anichron.UI && pnpm mutate\n' >>"$work/repo/.github/workflows/ci.yml"
check 'a workflow running StrykerJS directly fails' 1 'runs StrykerJS directly'

tree
printf '      - run: pnpm exec stryker run\n' >>"$work/repo/.github/workflows/ci.yml"
check 'a workflow calling stryker run fails' 1 'runs StrykerJS directly'

tree
printf '// Stryker disable next-line all\nexport const x = 1;\n' >"$work/repo/src/Anichron.UI/src/app/other.ts"
check 'a directive in a file the ADR does not name fails' 1 'src/Anichron.UI/src/app/other.ts: has a Stryker directive'

tree
printf '{ "scripts": { "m": "stryker run -m src/a.ts" } }\n' >"$work/repo/src/Anichron.UI/package.json"
check '--mutate at the end of a package script fails' 1 'package.json: passes a StrykerJS flag'

tree
printf 'jobs:\n  ui:\n    steps:\n      - run: scripts/ui-mutation-changed.sh --all\n' >"$work/repo/.github/workflows/mutation-divergence.yml"
check 'a weekly run not calling the split workflow fails' 1 'must call ui-mutation-split.yml'

tree
split_called mutation-divergence.yml 'publish: true'
printf 'jobs:\n  plan:\n    steps:\n      - run: scripts/tools.sh ui-mutation plan --all p.json\n' >"$work/repo/.github/workflows/ui-mutation-split.yml"
check 'a split workflow that does not plan by its caller'\''s pr fails' 1 'ui-mutation-split.yml: must plan with scripts/tools.sh ui-mutation plan --pr'

tree
split_called mutation-divergence.yml 'publish: true'
check 'a weekly run calling the split workflow without a pull request passes' 0 'matches its rules'

tree
split_called mutation-divergence.yml 'pr: ${{ github.event.pull_request.number }}'
check 'a weekly run passing a pull request fails' 1 'the weekly full run must pass no pr'

tree
split_called ci.yml 'pr: ${{ github.event.pull_request.number }}' 'base: ${{ github.base_ref }}'
check 'the pull request'\''s caller passing its number passes' 0 'matches its rules'

tree
split_called ci.yml 'pr: 0'
check 'a caller passing a pr other than the pull request'\''s number fails' 1 \
  '.github/workflows/ci.yml:7: passes ui-mutation-split.yml a pr other than the pull request'\''s number'
mkdir -p "$work/elsewhere"
assert_exit 'and fails the same when run from another folder' 1 \
  '.github/workflows/ci.yml:7: passes ui-mutation-split.yml a pr other than the pull request'\''s number' \
  bash -c 'cd "$1" && "$2" "$3"' _ "$work/elsewhere" "$script" "$work/repo"

tree
split_called ci.yml 'pr: ${{ github.event.pull_request.number }}' 'publish: true'
check 'a caller publishing a pull request'\''s run fails' 1 \
  '.github/workflows/ci.yml:7: publishes a pull request'\''s run as master'\''s baseline'

tree
split_called ci.yml 'publish: true' 'keep-red: true'
check 'a master push'\''s sweep keeping its red baseline passes' 0 'matches its rules'

tree
split_called ci.yml 'pr: ${{ github.event.pull_request.number }}' 'keep-red: true'
check 'a caller keeping a pull request'\''s run as the red baseline fails' 1 \
  '.github/workflows/ci.yml:7: keeps a red baseline'

tree
split_called mutation-divergence.yml 'publish: true' 'keep-red: true'
check 'a weekly run keeping a red baseline fails' 1 \
  'mutation-divergence.yml:3: keeps a red baseline'

tree
printf '        with:\n          name: ui-mutation-red\n' >>"$work/repo/.github/workflows/ci.yml"
check 'a workflow spelling the red artifact fails' 1 \
  ".github/workflows/ci.yml: spells a UI mutation artifact's name"

tree
split_called ci.yml 'publish: true'
printf '  pr:\n    steps:\n      - run: echo\n' >>"$work/repo/.github/workflows/ci.yml"
check 'a job named pr after a publishing caller is no input' 0 'matches its rules'

tree
split_called ci.yml 'pr: ${{ github.event.pull_request.number }} # pr: 0'
check 'a trailing comment is not part of the value' 0 'matches its rules'

tree
split_called ci.yml
printf '  flow: {uses: ./.github/workflows/ui-mutation-split.yml, with: {pr: 0}} # publish: true\n' >>"$work/repo/.github/workflows/ci.yml"
check 'a flow-style caller is read like a block-style one' 1 \
  ".github/workflows/ci.yml:10: passes ui-mutation-split.yml a pr other than the pull request's number"

tree
printf '        with:\n          name: ui-mutation-incremental\n' >>"$work/repo/.github/workflows/ci.yml"
check 'a workflow spelling an artifact name fails' 1 \
  ".github/workflows/ci.yml: spells a UI mutation artifact's name"

tree
printf 'gh api "actions/artifacts?name=ui-mutation-run-$pr"\n' >"$work/repo/scripts/other.sh"
check 'a script spelling an artifact name fails' 1 \
  "scripts/other.sh: spells a UI mutation artifact's name"

tree
printf 'internal static class Extra\n{\n    public const string Run = "ui-mutation-run-";\n}\n' >"$work/repo/$tool/Extra.cs"
check 'a file of the tool spelling an artifact name fails' 1 \
  "$tool/Extra.cs: spells a UI mutation artifact's name"

tree
printf '        with:\n          name: ui-mutation-plan\n' >>"$work/repo/.github/workflows/ci.yml"
check 'a workflow spelling the plan artifact fails' 1 \
  ".github/workflows/ci.yml: spells a UI mutation artifact's name"

tree
printf 'one="$2/ui-mutation-shard-1"\n' >"$work/repo/scripts/other.sh"
check 'a script spelling a shard artifact fails' 1 \
  "scripts/other.sh: spells a UI mutation artifact's name"

tree
printf '        with:\n          name: ui-mutation-shard-12\n' >>"$work/repo/.github/workflows/ci.yml"
check 'a workflow spelling any shard'\''s artifact fails' 1 \
  ".github/workflows/ci.yml: spells a UI mutation artifact's name"

tree
printf 'scripts/tools.sh ui-mutation plan --pr "$PR" reports/ui-mutation-plan.json\n' >"$work/repo/scripts/other.sh"
check 'a script naming the plan command or its file passes' 0 'matches its rules'

tree
printf 'echo incremental=ui-mutation-incremental\n' >>"$work/repo/scripts/ui-mutation-changed.sh"
check 'ui-mutation-changed.sh spelling an artifact name fails' 1 \
  "scripts/ui-mutation-changed.sh: spells a UI mutation artifact's name"

tree
printf 'name: ui-mutation-pr-x\n' >"$work/repo/scripts/ui-mutation-changed.test.sh"
check 'ArtifactNames.cs and the tests may spell them' 0 'matches its rules'

tree
rm "$work/repo/docs/adr/0014-ui.md"
check 'a missing ADR exits 2' 2 'cannot read'

tree
echo 'not json' >"$work/repo/src/Anichron.UI/stryker.config.json"
check 'an unreadable config exits 2' 2 'cannot read'

finish_tests
