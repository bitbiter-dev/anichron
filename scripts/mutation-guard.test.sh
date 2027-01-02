#!/usr/bin/env bash
# Tests for mutation-guard.sh. Run: scripts/verify.sh script-tests scripts/mutation-guard.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/mutation-guard.sh"
work=$(mktemp -d "${TMPDIR:-/tmp}/mutation-guard-test.XXXXXXXX")
trap 'rm -rf "$work"' EXIT
PATH="$here/fixtures/fake-dotnet:$PATH"

# A minimal repository that satisfies every rule.
tree() {
  rm -rf "$work/repo"
  mkdir -p "$work/repo/src/App" "$work/repo/docs/adr" "$work/repo/.github/workflows" "$work/repo/scripts"
  cat >"$work/repo/src/stryker-config.json" <<'EOF'
{ "stryker-config": { "test-runner": "mtp", "mutate": ["!**/Migrations/**", "!**/Shared/**", "!**/App/Wiring.cs"],
  "thresholds": { "high": 100, "low": 100, "break": 100 } } }
EOF
  mkdir -p "$work/repo/src/Shared"
  printf '<Project>\n  <PropertyGroup><IsMutationTarget>true</IsMutationTarget></PropertyGroup>\n</Project>\n' >"$work/repo/src/App/App.csproj"
  printf '<Project>\n  <PropertyGroup><IsMutationTarget>false</IsMutationTarget></PropertyGroup>\n</Project>\n' >"$work/repo/src/Shared/Shared.csproj"
  printf '<Solution>\n  <Project Path="App/App.csproj" />\n  <Project Path="Shared/Shared.csproj" />\n</Solution>\n' >"$work/repo/src/Anichron.slnx"
  printf '| `Migrations/**` | 1 |\n| `Shared/**` | 3 |\n| `App/Wiring.cs` | 2 |\n| `Hasher` | clears a buffer |\n' >"$work/repo/docs/adr/0005-scope.md"
  printf 'namespace App;\n\npublic class Hasher\n{\n    // Stryker disable once Statement\n}\n' >"$work/repo/src/App/Hasher.cs"
  printf 'jobs:\n  m:\n    steps:\n      - run: scripts/stryker-sweep.sh "${args[@]}" --output ../mutation\n' >"$work/repo/.github/workflows/ci.yml"
  printf 'jobs:\n  d:\n    steps:\n      - run: scripts/stryker-sweep.sh --concurrency 1\n' >"$work/repo/.github/workflows/mutation-divergence.yml"
  printf '#!/usr/bin/env bash\nargs+=(-m "**/x.cs" "--since:$base")\nscripts/stryker-sweep.sh "${args[@]}" --mutate "**/y.cs"\n' >"$work/repo/scripts/mutation-changed.sh"
  printf '#!/usr/bin/env bash\necho "stryker-sweep.sh needs --project"\nargs+=(--test-project "../$tests")\ndotnet stryker "${args[@]}"\n' >"$work/repo/scripts/stryker-sweep.sh"
}

check() { assert_exit "$1" "$2" "$3" "$script" "$work/repo"; }

echo 'mutation-guard.sh'

tree
check 'a conforming setup passes, including the sanctioned flags' 0 'matches its rules'

tree
sed -i.bak 's/"mtp"/"vstest"/' "$work/repo/src/stryker-config.json"
check 'a runner other than mtp fails' 1 'test-runner is "vstest"'

tree
sed -i.bak 's/"break": 100/"break": 99/' "$work/repo/src/stryker-config.json"
check 'a threshold below 100 fails' 1 'thresholds.break is 99'

tree
printf '      - run: scripts/stryker-sweep.sh --since master\n' >>"$work/repo/.github/workflows/ci.yml"
check '--since outside mutation-changed.sh fails' 1 'ci.yml: passes --since, sanctioned only in mutation-changed.sh'

tree
printf 'docker compose logs --since "$1" anichron-api\n' >"$work/repo/scripts/logs.sh"
check '--since to another tool than Stryker passes' 0 'matches its rules'

tree
printf '      - run: scripts/stryker-sweep.sh --with-baseline:master\n' >>"$work/repo/.github/workflows/ci.yml"
check '--with-baseline fails' 1 'ci.yml: passes --with-baseline'

tree
printf 'scripts/stryker-sweep.sh --with-baseline:master\n' >>"$work/repo/scripts/mutation-changed.sh"
check '--with-baseline fails in mutation-changed.sh too' 1 'mutation-changed.sh: passes --with-baseline'

tree
jq '."stryker-config".since = {"enabled": false, "ignore-changes-in": ["**/UI/**"]}' "$work/repo/src/stryker-config.json" >"$work/c.json" && cp "$work/c.json" "$work/repo/src/stryker-config.json"
check 'a disabled since section passes' 0 'matches its rules'

tree
jq '."stryker-config".since = {"ignore-changes-in": ["**/UI/**"]}' "$work/repo/src/stryker-config.json" >"$work/c.json" && cp "$work/c.json" "$work/repo/src/stryker-config.json"
check 'a since section without enabled false fails' 1 'since.enabled is null, must be false'

tree
printf '      - run: scripts/stryker-sweep.sh --break-at 90\n' >>"$work/repo/.github/workflows/ci.yml"
check 'a threshold flag fails' 1 'passes a threshold flag'

tree
printf '      - run: scripts/stryker-sweep.sh --concurrency 2\n' >>"$work/repo/.github/workflows/ci.yml"
check '--concurrency outside the divergence job fails' 1 '.github/workflows/ci.yml: passes --concurrency'

tree
printf '      - run: scripts/stryker-sweep.sh -m "**/z.cs"\n' >>"$work/repo/.github/workflows/ci.yml"
check '-m outside mutation-changed.sh fails' 1 '.github/workflows/ci.yml: passes --mutate'

tree
printf '      - run: scripts/stryker-sweep.sh --project App.csproj\n' >>"$work/repo/.github/workflows/mutation-divergence.yml"
check '--project outside mutation-changed.sh fails' 1 \
  '.github/workflows/mutation-divergence.yml: passes --project'

tree
printf '      - run: scripts/stryker-sweep.sh --project App.csproj\n' >>"$work/repo/.github/workflows/ci.yml"
check '--project in ci.yml fails' 1 '.github/workflows/ci.yml: passes --project'

tree
printf '#!/usr/bin/env bash\nargs=(--project App.csproj -m "**/x.cs" "--since:abc")\nscripts/stryker-sweep.sh "${args[@]}"\n' >"$work/repo/scripts/other.sh"
check '--since built in an array and passed on another line fails' 1 'scripts/other.sh: passes --since'
check '--mutate built in an array and passed on another line fails' 1 'scripts/other.sh: passes --mutate'
check '--project built in an array and passed on another line fails' 1 'scripts/other.sh: passes --project'

tree
printf '      - run: |\n          args=(-m "**/z.cs")\n          scripts/stryker-sweep.sh "${args[@]}"\n' >>"$work/repo/.github/workflows/ci.yml"
check '-m built in a workflow step and passed on another line fails' 1 '.github/workflows/ci.yml: passes --mutate'

tree
printf '      - run: dotnet ef database update --project src/App -m x --since y\n' >>"$work/repo/.github/workflows/ci.yml"
check 'a flag in a workflow step that does not run Stryker passes' 0 'matches its rules'

tree
printf '#!/usr/bin/env bash\nargs=(--mutate src/a.ts)\npnpm exec stryker run "${args[@]}"\n' >"$work/repo/scripts/ui-other.sh"
check 'a StrykerJS caller'"'"'s --mutate passes' 0 'matches its rules'

tree
mkdir -p "$work/repo/.husky"
printf '{ "tasks": [ {\n  "command": "dotnet",\n  "args": ["stryker", "--since:abc"]\n} ] }\n' >"$work/repo/.husky/task-runner.json"
check '--since in a hook task'"'"'s args fails' 1 '.husky/task-runner.json: passes --since'

tree
printf '      - run: dotnet stryker --output ../other\n' >>"$work/repo/.github/workflows/mutation-divergence.yml"
check 'a workflow running dotnet stryker directly fails' 1 \
  '.github/workflows/mutation-divergence.yml: runs dotnet stryker directly'

tree
printf 'dotnet stryker --project App.csproj\n' >>"$work/repo/scripts/mutation-changed.sh"
check 'a script running dotnet stryker directly fails' 1 \
  'scripts/mutation-changed.sh: runs dotnet stryker directly'

tree
printf '      - run: scripts/stryker-sweep.sh --test-project ../Other.Tests.Unit/Other.Tests.Unit.csproj\n' >>"$work/repo/.github/workflows/ci.yml"
check '--test-project outside stryker-sweep.sh fails' 1 \
  '.github/workflows/ci.yml: passes --test-project'

tree
sed -i.bak 's|"!\*\*/Shared/\*\*", ||' "$work/repo/src/stryker-config.json"
check 'an opted-out project the full sweep would mutate fails' 1 \
  'Shared/Shared.csproj opts out of IsMutationTarget, but stryker-config.json'"'"'s mutate has no "!**/Shared/**"'

tree
sed -i.bak 's|"!\*\*/Shared/\*\*"|"!**/Shared/**", "!**/App/**"|' "$work/repo/src/stryker-config.json"
printf '| `App/**` | 4 |\n' >>"$work/repo/docs/adr/0005-scope.md"
check 'excluding a whole target project fails' 1 \
  'stryker-config.json excludes all of App, a mutation target; set IsMutationTarget to false in App/App.csproj instead'

weekly_project() {
  mkdir -p "$work/repo/src/$1"
  printf '<Project>\n  <PropertyGroup><IsMutationTarget>true</IsMutationTarget>\n  <IsMutatedWeeklyOnly>true</IsMutatedWeeklyOnly></PropertyGroup>\n</Project>\n' >"$work/repo/src/$1/$1.csproj"
  sed -i.bak "s|</Solution>|  <Project Path=\"$1/$1.csproj\" /></Solution>|" "$work/repo/src/Anichron.slnx"
}
references() {
  printf '<Project>\n  <PropertyGroup><IsMutationTarget>true</IsMutationTarget></PropertyGroup>\n  <ItemGroup><ProjectReference Include="%s" /></ItemGroup>\n</Project>\n' "$2" >"$work/repo/src/$1/$1.csproj"
}

tree
weekly_project Tooling
touch "$work/repo/src/App/Dockerfile"
check 'a weekly-only project that does not ship passes' 0 'matches its rules'

tree
weekly_project Host
touch "$work/repo/src/Host/Dockerfile"
check 'a weekly-only project with an image of its own fails' 1 'Host/Host.csproj ships'

tree
weekly_project Core
mkdir -p "$work/repo/src/Middle"
references App '..\Middle\Middle.csproj'
references Middle '../Core/Core.csproj'
touch "$work/repo/src/App/Dockerfile"
check 'a weekly-only project a shipped one references through another fails' 1 'Core/Core.csproj ships'

tree
weekly_project Tooling
check 'a weekly-only project fails when nothing says what ships' 1 'no src/*/Dockerfile tells which projects ship'

tree
weekly_project Tooling
touch "$work/repo/src/App/Dockerfile"
sed -i.bak 's|"!\*\*/Shared/\*\*"|"!**/Shared/**", "!**/Tooling/**"|' "$work/repo/src/stryker-config.json"
printf '| `Tooling/**` | 4 |\n' >>"$work/repo/docs/adr/0005-scope.md"
check 'excluding a whole weekly-only project fails' 1 'stryker-config.json excludes all of Tooling, a mutation target'

tree
rm "$work/repo/src/Anichron.slnx"
check 'an unreadable solution exits 2' 2 'cannot list the mutation target projects'

tree
printf 'namespace App;\n\npublic class Unlisted\n{\n    // Stryker disable once String\n}\n' >"$work/repo/src/App/Unlisted.cs"
check 'a directive in a file ADR 0005 does not name fails' 1 'src/App/Unlisted.cs: has a Stryker directive'

tree
sed -i.bak 's#"!\*\*/App/Wiring.cs"#"!**/App/Wiring.cs", "!**/App/Other.cs"#' "$work/repo/src/stryker-config.json"
check 'an excluded path ADR 0005 does not name fails' 1 'excludes App/Other.cs'

tree
mkdir -p "$work/repo/src/Anichron.Tools/StrykerOutput/run/reports"
echo '{ "source": "mutation-part-" }' >"$work/repo/src/Anichron.Tools/StrykerOutput/run/reports/mutation-report.json"
check "a local run's report spelling an artifact name passes" 0 'mutation setup matches its rules'

for file in .github/workflows/ci.yml scripts/mutation-merge.sh src/Anichron.Tools/Mutation/Plan.cs; do
  tree
  mkdir -p "$(dirname "$work/repo/$file")"
  printf 'name: mutation-part-App\n' >>"$work/repo/$file"
  check "$file spelling a project report's artifact name fails" 1 "$file: spells a project report's artifact name"
done

tree
mkdir -p "$work/repo/src/Anichron.Tools/Stryker"
printf 'const string prefix = "mutation-part-";\n' >"$work/repo/src/Anichron.Tools/Stryker/ProjectReports.cs"
printf 'name: mutation-part-x\n' >"$work/repo/scripts/merge.test.sh"
check 'ProjectReports.cs and the tests may spell it' 0 'matches its rules'

tree
rm "$work/repo/docs/adr/0005-scope.md"
check 'a missing ADR is a usage error' 2 'cannot read'

finish_tests
