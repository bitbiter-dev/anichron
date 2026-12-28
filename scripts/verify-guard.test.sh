#!/usr/bin/env bash
# Tests for verify-guard.sh. Run: scripts/verify.sh script-tests scripts/verify-guard.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/verify-guard.sh"

tmp=$(cd "$(mktemp -d "${TMPDIR:-/tmp}/verify-guard.XXXXXXXX")" && pwd -P)
trap 'rm -rf "$tmp"' EXIT
repo="$tmp/repo"
other="$tmp/other"
older="$tmp/older"
for checkout in "$repo" "$other" "$older"; do
  git init -q "$checkout"
  mkdir -p "$checkout/scripts" "$checkout/src/Anichron.UI/src" "$checkout/src/Anichron.Core.Tests.Unit"
  touch "$checkout/src/Anichron.UI/src/a.ts" "$checkout/scripts/docs-guard.sh" "$checkout/src/Anichron.slnx" "$checkout/src/docker-compose.e2e.yml"
done
for checkout in "$repo" "$other"; do
  cp "$here/verification.json" "$checkout/scripts/"
  touch "$checkout/scripts/verify.sh"
done
touch "$tmp/loose.sh"

# hook <command> [<cwd>]: the hook's exit status and stderr for a Bash call
hook() {
  jq -n --arg c "$1" --arg d "${2:-$repo}" '{tool_name: "Bash", cwd: $d, tool_input: {command: $c}}' | { "$script" >/dev/null; } 2>&1
}

# expect_blocked <label> <replacement> <command> [<cwd>]
expect_blocked() { assert_exit "$1" 2 "$2" hook "$3" "${4:-$repo}"; }

# expect_allowed <label> <command> [<cwd>]
expect_allowed() { assert_output "$1" 0 '' hook "$2" "${3:-$repo}"; }

echo 'verify-guard.sh'

expect_blocked 'a build' ' scripts/verify.sh build ' 'dotnet build'
expect_blocked 'a build of one project' ' scripts/verify.sh build ' 'dotnet build src/Anichron.Core.Tests.Unit -v q'
expect_blocked 'a test' ' scripts/verify.sh test ' 'dotnet test --project src/Anichron.Core.Tests.Unit'
expect_blocked 'the integration tests' ' scripts/verify.sh integration ' 'dotnet test --solution src -p:TestSuite=Integration'
expect_blocked 'every test' ' scripts/verify.sh integration ' 'dotnet test --solution src --property:TestSuite=All'
expect_blocked 'the unit tests by name' ' scripts/verify.sh test ' 'dotnet test --solution src -p:TestSuite=Unit'
expect_blocked 'a format check' ' scripts/verify.sh format ' 'dotnet format --verify-no-changes src/'
expect_blocked 'a fixing format' ' scripts/verify.sh format --fix ' 'dotnet format src/'
expect_blocked 'Stryker itself' ' scripts/verify.sh mutation ' 'TMPDIR=/x dotnet stryker'
expect_blocked 'Stryker as a local tool' ' scripts/verify.sh mutation ' 'dotnet tool run dotnet-stryker'
expect_blocked 'a script behind a check' ' scripts/verify.sh mutation ' 'scripts/mutation-changed.sh --retest'
expect_blocked 'the same with ./' ' scripts/verify.sh mutation ' './scripts/mutation-changed.sh'
expect_blocked 'a script run by bash' ' scripts/verify.sh script-tests ' 'bash scripts/script-tests.sh'
expect_blocked 'the UI script tests' ' scripts/verify.sh ui-script-tests ' 'scripts/script-tests.sh --ui'
expect_blocked 'one script test' ' scripts/verify.sh script-tests ' 'scripts/verify-guard.test.sh'
expect_blocked 'a guard' ' scripts/verify.sh docs ' 'scripts/docs-guard.sh'
expect_blocked 'a guard from its own directory' "$repo/scripts/verify.sh docs " 'cd scripts && ./docs-guard.sh'
expect_blocked 'a guard by its absolute path' ' scripts/verify.sh docs ' "$repo/scripts/docs-guard.sh"
expect_blocked 'a judging derivation' ' scripts/verify.sh schema ' 'scripts/derive.sh schema --check'
expect_blocked 'shellcheck' ' scripts/verify.sh shellcheck ' 'shellcheck scripts/docs-guard.sh'

expect_blocked 'a pnpm script' ' scripts/verify.sh ui-test ' 'pnpm --dir src/Anichron.UI test'
expect_blocked 'a pnpm script with run' ' scripts/verify.sh ui-lint ' 'pnpm -C src/Anichron.UI run lint'
expect_blocked 'a pnpm script with run and a flag' ' scripts/verify.sh ui-test ' 'pnpm --dir src/Anichron.UI run -s test'
expect_blocked 'a tool after --' ' scripts/verify.sh ui-lint ' 'pnpm --dir src/Anichron.UI exec -- eslint .'
expect_blocked 'a tool through pnpm exec' ' scripts/verify.sh ui-lint ' 'pnpm --dir src/Anichron.UI exec eslint src'
expect_blocked 'a tool through pnpm alone' ' scripts/verify.sh ui-test ' 'pnpm --dir=src/Anichron.UI vitest run'
expect_blocked 'a tool through npx' "$repo/scripts/verify.sh ui-typecheck " 'npx tsc -p tsconfig.app.json' "$repo/src/Anichron.UI"
expect_blocked 'a tool in node_modules' "$repo/scripts/verify.sh ui-format --fix " 'cd src/Anichron.UI && node_modules/.bin/prettier --write .'
expect_blocked 'a fixing linter' ' scripts/verify.sh ui-lint --fix ' 'pnpm --dir src/Anichron.UI exec eslint --fix .'
expect_blocked 'the fixing format script' ' scripts/verify.sh ui-format --fix ' 'pnpm --dir src/Anichron.UI format:fix'

expect_blocked 'after a variable' ' scripts/verify.sh build ' 'A=1 B=2 dotnet build'
expect_blocked 'after env with flags' ' scripts/verify.sh build ' 'env -u X A=1 dotnet build'
expect_blocked 'after timeout with flags' ' scripts/verify.sh build ' 'timeout -k 5 600 dotnet build'
expect_blocked 'after several wrappers' ' scripts/verify.sh build ' 'time -p nohup exec dotnet build'
expect_blocked 'after nice' ' scripts/verify.sh build ' 'nice -n 5 dotnet build'
expect_blocked 'after xargs' ' scripts/verify.sh shellcheck ' 'ls scripts/*.sh | xargs -n 1 shellcheck'
expect_blocked 'inside bash -c' ' scripts/verify.sh build ' "bash -c 'cd . && dotnet build'"
expect_blocked 'inside bash with flags' ' scripts/verify.sh build ' "bash -euo pipefail -c 'dotnet build'"
expect_blocked 'in a loop' ' scripts/verify.sh build ' 'for i in 1 2; do dotnet build; done'
expect_blocked 'in a condition' ' scripts/verify.sh build ' 'if ! dotnet build; then echo no; fi'
expect_blocked 'before a pipe' ' scripts/verify.sh test ' 'dotnet test --solution src 2>&1 | tail -5'
expect_blocked 'after a heredoc' ' scripts/verify.sh build ' $'cat > x <<\'E\'\nhello\nE\ndotnet build'

expect_blocked 'another checkout by cd' "$other/scripts/verify.sh build " "cd $other/src && dotnet build"
expect_blocked 'another checkout by --project' "$other/scripts/verify.sh test " "dotnet test --project $other/src/Anichron.Core.Tests.Unit"
expect_blocked 'another checkout by --solution=' "$other/scripts/verify.sh test " "dotnet test --solution=$other/src/Anichron.slnx"
expect_blocked 'another checkout by --dir' "$other/scripts/verify.sh ui-test " "pnpm --dir $other/src/Anichron.UI test"
expect_blocked 'another checkout by a file' "$other/scripts/verify.sh shellcheck " "shellcheck $other/scripts/docs-guard.sh"
expect_blocked 'another checkout by its script' "$other/scripts/verify.sh docs " "$other/scripts/docs-guard.sh"

stack='docker compose -f src/docker-compose.e2e.yml'
expect_blocked 'starting the E2E stack' ' scripts/verify.sh e2e ' "$stack up --detach --wait"
expect_blocked 'the same with a project name and --file=' ' scripts/verify.sh e2e ' 'E2E_PORT=8450 docker compose -p mine --file=src/docker-compose.e2e.yml up -d'
expect_blocked 'the same between other files' ' scripts/verify.sh e2e ' 'docker compose -f a.yml -f src/docker-compose.e2e.yml -f b.yml up'
expect_blocked 'the same from its directory' "$repo/scripts/verify.sh e2e " 'cd src && docker-compose -f docker-compose.e2e.yml up'
expect_blocked "another checkout's E2E stack" "$other/scripts/verify.sh e2e " "docker compose -f $other/src/docker-compose.e2e.yml up"
expect_blocked 'the same by --file=' "$other/scripts/verify.sh e2e " "docker compose --file=$other/src/docker-compose.e2e.yml up"
for verb in create start restart run; do
  expect_blocked "the E2E stack with $verb" ' scripts/verify.sh e2e ' "$stack $verb anichron-migrate"
  expect_blocked "the same with docker-compose" ' scripts/verify.sh e2e ' "docker-compose -f src/docker-compose.e2e.yml $verb anichron-migrate"
done

for verb in 'logs anichron-api' ps 'down --volumes'; do expect_allowed "the E2E stack with $verb" "$stack $verb"; done
expect_allowed 'the development stack' 'docker compose -f src/docker-compose.yml up'
expect_allowed 'a script that starts its own E2E stack' 'scripts/upgrade-check.sh --from HEAD anichron-api:local anichron-worker:local'
expect_allowed 'a checkout without verify.sh' 'dotnet build' "$older"
expect_allowed 'a cd into one' "cd $older && dotnet build"
expect_allowed 'its files from here' "shellcheck $older/scripts/docs-guard.sh"
expect_allowed 'a file outside every checkout' "shellcheck $tmp/loose.sh"
expect_allowed 'a directory outside every checkout' 'dotnet build' "$tmp"
expect_allowed 'verify.sh itself' 'scripts/verify.sh test src/Anichron.Core.Tests.Unit -- --filter-class A'
expect_allowed 'dotnet run' 'dotnet run --project src/Anichron.API -- migrate'
expect_allowed 'a restore' 'dotnet restore src --force-evaluate'
expect_allowed 'pnpm install' 'pnpm --dir src/Anichron.UI install'
expect_allowed 'the dev server' 'pnpm --dir src/Anichron.UI dev'
expect_allowed 'a derivation that writes' 'scripts/derive.sh openapi'
expect_allowed 'the shell builtin test' 'test -f x && [ -d y ]'
expect_allowed "a tool's version" 'shellcheck --version'
expect_allowed "a command's help" 'dotnet test --help'
expect_allowed 'a search for a tool' "grep -rn 'dotnet test' docs"
expect_allowed 'a tool in quoted text' 'git commit -m "run dotnet build; then dotnet test"'
expect_allowed 'a tool in a heredoc' $'cat > notes.md <<\'E\'\ndotnet build\nE'
expect_allowed 'a tool in an indented heredoc' $'cat > notes.md <<-E\n\tdotnet build\n\tE'
expect_allowed 'reading a script' 'cat scripts/mutation-changed.sh'

out=$(echo 'not json' | "$script" 2>&1); status=$?
assert_eq 'malformed input passes' '0:' "$status:$out"
out=$(jq -n '{tool_name: "Read", tool_input: {file_path: "x"}}' | "$script" 2>&1); status=$?
assert_eq 'another tool passes' '0:' "$status:$out"

finish_tests
