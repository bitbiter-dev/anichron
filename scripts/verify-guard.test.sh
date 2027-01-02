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
  jq -n --arg c "$1" --arg d "${2:-$repo}" '{tool_name: "Bash", cwd: $d, tool_input: {command: $c}}' | { HOME="$tmp" "$script" >/dev/null; } 2>&1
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

expect_blocked 'output to a file elsewhere' ' scripts/verify.sh build ' 'dotnet build > /dev/null 2>&1'
expect_blocked 'the same without the blank' ' scripts/verify.sh build ' 'dotnet build >/dev/null'
expect_blocked 'errors to a file elsewhere' ' scripts/verify.sh ui-test ' 'pnpm --dir src/Anichron.UI test 2> /dev/null'
expect_blocked 'both to a file elsewhere' ' scripts/verify.sh mutation ' 'dotnet stryker &> /dev/null'
expect_blocked 'input from a file elsewhere' ' scripts/verify.sh ui-format ' 'pnpm --dir src/Anichron.UI exec prettier --check . < /dev/null'
expect_blocked 'a redirect before the command' ' scripts/verify.sh build ' "> $tmp/log dotnet build"
expect_blocked 'an argument after a redirect' ' scripts/verify.sh integration ' 'dotnet test --solution src 2>&1 -p:TestSuite=Integration'
expect_blocked 'an output directory elsewhere' ' scripts/verify.sh build ' "dotnet build -o $tmp"
expect_blocked 'an output directory before the project' "$other/scripts/verify.sh build " "dotnet build --output $tmp $other/src"
expect_blocked 'a report elsewhere' ' scripts/verify.sh format ' "dotnet format --verify-no-changes --report $tmp"
expect_blocked 'a diagnosis elsewhere' ' scripts/verify.sh test ' "dotnet test --diag $tmp"
expect_blocked 'coverage elsewhere' ' scripts/verify.sh ui-test ' "pnpm vitest run --coverage.reportsDirectory $tmp"
expect_blocked 'a file here after one outside every checkout' ' scripts/verify.sh shellcheck ' "shellcheck $tmp/loose.sh scripts/docs-guard.sh"

expect_blocked 'a cd to ~' "$repo/scripts/verify.sh build " 'cd ~/repo/src && dotnet build' "$tmp"
expect_blocked 'a cd to $HOME' ' scripts/verify.sh build ' 'cd "$HOME/repo" && dotnet build' "$tmp"
expect_blocked 'a cd to ${HOME}' ' scripts/verify.sh build ' 'cd "${HOME}/other" && dotnet build' "$tmp"
expect_blocked 'a cd to a substitution' ' scripts/verify.sh build ' 'cd "$(git rev-parse --show-toplevel)/src" && dotnet build'
expect_blocked 'the same unquoted' ' scripts/verify.sh build ' 'cd $(git rev-parse --show-toplevel) && dotnet build'
expect_blocked 'a cd to a variable' ' scripts/verify.sh build ' 'cd "$root" && dotnet build'
expect_blocked 'a cd to a directory not there yet' "$repo/scripts/verify.sh build " 'mkdir -p new/dir; cd new/dir; dotnet build'
expect_blocked 'a cd below $HOME to a variable' ' scripts/verify.sh build ' 'cd "$HOME/$name" && dotnet build'
expect_blocked 'a cd with a flag' "$other/scripts/verify.sh build " "cd -P -- $other/src && dotnet build"
expect_blocked 'a cd and back' ' scripts/verify.sh build ' "cd $tmp && ls; cd - && dotnet build"
expect_blocked 'a tool directory in a variable' ' scripts/verify.sh ui-test ' 'pnpm --dir "$root/src/Anichron.UI" test'
expect_blocked 'a script by a path in a variable' ' scripts/verify.sh docs ' '"$root/scripts/docs-guard.sh"'
expect_blocked "another checkout's script by ~" "$other/scripts/verify.sh docs " 'bash ~/other/scripts/docs-guard.sh'
expect_blocked 'another checkout by ~' "$other/scripts/verify.sh ui-test " 'pnpm --dir ~/other/src/Anichron.UI test'

expect_blocked 'after a cd in a subshell' ' scripts/verify.sh build ' "(cd $tmp && ls); dotnet build"
expect_blocked 'after a cd in a substitution' ' scripts/verify.sh build ' "x=\$(cd $tmp && pwd); dotnet build"
expect_blocked 'after a cd in bash -c' ' scripts/verify.sh build ' "bash -c 'cd $tmp'; dotnet build"
expect_blocked 'in the subshell of a cd' "$other/scripts/verify.sh build " "(cd $other/src && (dotnet build))"
expect_blocked 'between nested subshells' "$other/scripts/verify.sh build " "(cd $other/src; (cd $tmp; ls); dotnet build)"

expect_blocked 'a substitution in double quotes' ' scripts/verify.sh build ' 'out="$(dotnet build)"'
expect_blocked 'one with quotes of its own' ' scripts/verify.sh test ' 'echo "got: $(dotnet test --solution "src" | tail -1) lines"'
expect_blocked 'a process substitution' ' scripts/verify.sh build ' 'diff <(dotnet build) old.txt'
expect_blocked 'after a substitution in an argument' ' scripts/verify.sh integration ' 'dotnet test --solution "$(pwd)/src" -p:TestSuite=Integration'

expect_blocked 'after an apostrophe in a comment' ' scripts/verify.sh build ' $'ls # don\'t\ndotnet build'
expect_blocked 'after a comment line with a quote' ' scripts/verify.sh build ' $'# say "hi\ndotnet build'
expect_blocked 'after an escaped quote in an ANSI-C string' ' scripts/verify.sh build ' $'echo $\'it\\\'s\'\ndotnet build'
expect_blocked 'after a # inside a word' ' scripts/verify.sh build ' 'echo a#b; dotnet build'

expect_blocked 'after a heredoc ended by a word with -' ' scripts/verify.sh build ' $'cat <<"A-B"\nhello\nA-B\ndotnet build'
expect_blocked 'after a heredoc ended by a word with .' ' scripts/verify.sh build ' $'cat <<E.F > x\nit\'s\nE.F\ndotnet build'
expect_blocked 'after two heredocs' ' scripts/verify.sh build ' $'cat <<A - <<\\B\na\nA\nb\nB\ndotnet build'
expect_blocked 'on the line of a heredoc' ' scripts/verify.sh build ' $'cat <<E && dotnet build\nhello\nE'
expect_blocked 'after a shift' ' scripts/verify.sh build ' $'echo $((1 << n))\ndotnet build'
expect_blocked 'after a shift in (( ))' ' scripts/verify.sh build ' $'((x = 1 << n))\ndotnet build'
expect_blocked 'after a quoted <<' ' scripts/verify.sh build ' $'grep "<<EOF" x\ndotnet build'
expect_blocked 'after a here-string' ' scripts/verify.sh build ' $'cat <<<EOF\ndotnet build'

expect_blocked 'npm test' "$repo/scripts/verify.sh ui-test " 'npm test' "$repo/src/Anichron.UI"
expect_blocked 'npm t' ' scripts/verify.sh ui-test ' 'npm --prefix src/Anichron.UI t'
expect_blocked 'npm run' ' scripts/verify.sh ui-lint ' 'npm run lint --prefix src/Anichron.UI'
expect_blocked "another checkout by npm's --prefix" "$other/scripts/verify.sh ui-lint " "npm --prefix $other/src/Anichron.UI run-script lint"
expect_blocked 'a tool through npm exec' ' scripts/verify.sh ui-test ' 'npm exec -- vitest run'
expect_blocked 'npm run with a flag before the script' ' scripts/verify.sh ui-lint ' 'npm run --prefix src/Anichron.UI lint'
expect_blocked 'pnpm run with one' "$other/scripts/verify.sh ui-test " "pnpm run --dir $other/src/Anichron.UI test"
expect_blocked 'pnpm exec with one' ' scripts/verify.sh ui-test ' 'pnpm exec --dir src/Anichron.UI vitest run'
expect_blocked 'npm exec with one' ' scripts/verify.sh ui-test ' 'npm exec --prefix src/Anichron.UI -- vitest run'
expect_blocked 'npm in the message' 'Not directly: `npm test`' 'npm test'
expect_blocked 'npx with a package' ' scripts/verify.sh ui-typecheck ' 'npx -p typescript tsc'
expect_blocked 'pnpm t' ' scripts/verify.sh ui-test ' 'pnpm t'
expect_blocked 'pnpm run-script' ' scripts/verify.sh ui-test ' 'pnpm run-script test'
expect_blocked 'pnpm with a filter' ' scripts/verify.sh ui-test ' 'pnpm --filter x test'
expect_blocked 'pnpm by its path' ' scripts/verify.sh ui-test ' '/opt/homebrew/bin/pnpm test'
expect_blocked 'a unit test project run as a program' ' scripts/verify.sh test ' 'dotnet run --project src/Anichron.Core.Tests.Unit'
expect_blocked 'the integration test project run as a program' ' scripts/verify.sh integration ' 'dotnet run --project src/Anichron.Tests.Integration'
expect_blocked 'the script behind one mutation run' ' scripts/verify.sh mutation ' 'scripts/stryker-sweep.sh --project Anichron.Core.csproj'
expect_blocked 'eval' ' scripts/verify.sh build ' 'eval "dotnet build"'
expect_blocked 'after gtimeout' ' scripts/verify.sh build ' 'gtimeout 600 dotnet build'

expect_blocked 'a check with targets offers them' 'verify.sh docs [<target>...] [-- <flag>...],' 'scripts/docs-guard.sh'
expect_blocked 'one with projects as targets too' 'verify.sh test [<target>...] [-- <flag>...],' 'dotnet test'
expect_blocked 'a check without targets does not' 'verify.sh build [-- <flag>...],' 'dotnet build'

expect_blocked 'after time by its path, with a flag' ' scripts/verify.sh build ' '/usr/bin/time -l dotnet build'
expect_blocked 'after time with a value' ' scripts/verify.sh build ' '/usr/bin/time -o log dotnet build'
expect_blocked 'after xargs with a long flag' ' scripts/verify.sh shellcheck ' 'ls scripts/*.sh | xargs --max-procs 4 shellcheck'
expect_blocked 'after xargs with a placeholder' ' scripts/verify.sh shellcheck ' 'ls scripts/*.sh | xargs -J % shellcheck %'
expect_blocked 'after xargs with bundled flags' ' scripts/verify.sh shellcheck ' 'find scripts -print0 | xargs -0P 4 shellcheck'
expect_blocked 'after nice with a long flag' ' scripts/verify.sh build ' 'nice --adjustment 5 dotnet build'
expect_blocked 'after exec with a name' ' scripts/verify.sh build ' 'exec -a x dotnet build'
expect_blocked 'npm with a value before the script' ' scripts/verify.sh ui-test ' 'npm --cache /tmp test'
expect_blocked 'pnpm with one' ' scripts/verify.sh ui-test ' 'pnpm --store-dir /tmp test'
expect_blocked 'pnpm with another directory' ' scripts/verify.sh ui-test ' 'pnpm --dir src/Anichron.UI --modules-dir x test'
expect_blocked 'pnpm with one after run' ' scripts/verify.sh ui-lint ' 'pnpm run --registry http://localhost lint'
expect_blocked 'npm with a flag that takes none' ' scripts/verify.sh ui-test ' 'npm --silent test'
expect_blocked 'npm it' ' scripts/verify.sh ui-test ' 'npm it'
expect_blocked 'pnpx' ' scripts/verify.sh ui-test ' 'pnpx vitest run'
expect_blocked 'corepack' ' scripts/verify.sh ui-test ' 'corepack pnpm test'
expect_blocked 'corepack with a version' ' scripts/verify.sh ui-test ' 'corepack pnpm@9 test'
expect_blocked 'in a function' ' scripts/verify.sh build ' 'function f { dotnet build; }; f'
expect_blocked 'in one with parentheses' ' scripts/verify.sh build ' 'f() { dotnet build; }; f'

expect_blocked 'after a cd in the background' ' scripts/verify.sh build ' "cd $tmp & dotnet build"
expect_blocked 'after a list with a cd in the background' ' scripts/verify.sh build ' "cd $tmp && ls & dotnet build"
expect_blocked 'after a cd before a pipe' ' scripts/verify.sh build ' "cd $tmp | cat; dotnet build"
expect_blocked 'after a cd that reads a pipe' ' scripts/verify.sh build ' "ls | cd $tmp; dotnet build"
expect_blocked 'after one across a line break' ' scripts/verify.sh build ' "ls |"$'\n'"cd $tmp; dotnet build"
expect_blocked 'after a subshell in a pipeline' "$other/scripts/verify.sh build " "ls | (cat); cd $other/src; dotnet build"
expect_blocked 'after a cd in a list before the one in the background' "$other/scripts/verify.sh build " "cd $other/src; cd $tmp & dotnet build"
expect_blocked 'after a cd to ..' "$other/scripts/verify.sh build " "cd $tmp/./older/../other/src/../scripts && dotnet build"
expect_blocked 'a script by a path with ..' ' scripts/verify.sh docs ' 'src/../scripts/./docs-guard.sh'

expect_blocked 'a command given to npx' ' scripts/verify.sh ui-test ' 'npx -c "vitest run"'
expect_blocked 'one given to npm exec' ' scripts/verify.sh ui-test ' 'npm exec --call "vitest run"'
expect_blocked 'the same with =' ' scripts/verify.sh ui-test ' 'npm exec --call="cd . && vitest run"'
expect_blocked 'one in another checkout' "$other/scripts/verify.sh ui-test " "npm --prefix $other/src/Anichron.UI exec -c 'vitest run'"

expect_blocked 'inside bash with a long flag' ' scripts/verify.sh build ' "bash --norc -c 'dotnet build'"
expect_blocked 'inside bash with a file for one' ' scripts/verify.sh build ' "bash --rcfile x -c 'dotnet build'"
expect_blocked 'inside bash after --' ' scripts/verify.sh build ' "bash -c -- 'dotnet build'"
expect_blocked 'in the arguments of sh -c' ' scripts/verify.sh ui-mutation ' "sh -c 'rm -rf \"\$1\" && shift && exec \"\$@\"' sh .stryker-tmp pnpm exec stryker run"
expect_blocked 'in those after a shift by two' ' scripts/verify.sh build ' "bash -c 'shift 2; \$*' sh a b dotnet build"
expect_blocked 'in one argument' ' scripts/verify.sh build ' "bash -c '\$2 \"\${3}\"' sh a dotnet build"
expect_blocked 'in the arguments an eval reads' ' scripts/verify.sh build ' "bash -c 'eval \"\$@\"' sh dotnet build"
expect_blocked 'in those after a shift by a variable' ' scripts/verify.sh build ' "bash -c 'shift \$n; \"\$@\"' sh dotnet build"
expect_blocked 'in the name and the arguments of sh -c' ' scripts/verify.sh build ' "sh -c '\"\$0\" \"\$@\"' dotnet build"
expect_blocked 'in the arguments from the second on' ' scripts/verify.sh build ' "bash -c '\"\${@:2}\"' sh x dotnet build"
expect_blocked 'after an argument a function gets' ' scripts/verify.sh build ' "bash -c 'f() { timeout \"\$1\" dotnet build; }; f 60'"
expect_blocked 'after an argument nothing says, in an eval' ' scripts/verify.sh build ' "eval 'timeout \"\$1\" dotnet build'"
expect_allowed 'a tool named to a command a function gets' "bash -c 'say() { \$1 dotnet test; }; say echo'"
expect_allowed 'a tool searched for in the arguments of sh -c' "sh -c 'grep -r \"\$@\"' sh dotnet build"
expect_allowed 'a tool in an argument sh -c shifts away' "sh -c 'shift 2; \"\$@\"' sh dotnet build ls"
expect_allowed 'the name sh -c gives its shell' "sh -c '\"\$@\"' shellcheck"
expect_blocked 'inside bash with a flag after -c' ' scripts/verify.sh build ' "bash -c -e 'dotnet build'"
expect_blocked 'inside bash with -c first in a bundle' ' scripts/verify.sh build ' "bash -ce 'dotnet build'"
expect_blocked 'inside bash with a shell option' ' scripts/verify.sh build ' "bash -O extglob -c 'dotnet build'"
expect_blocked 'inside bash with one turned off' ' scripts/verify.sh build ' "bash +O extglob +e -c 'dotnet build'"
expect_blocked 'a script run by bash with a shell option' ' scripts/verify.sh docs ' 'bash -O extglob scripts/docs-guard.sh'
expect_blocked 'after env --split-string=' ' scripts/verify.sh build ' 'env --split-string="A=1 dotnet build"'
expect_blocked 'after env --split-string' ' scripts/verify.sh build ' 'env --split-string "dotnet build"'
expect_blocked 'after env -S' ' scripts/verify.sh build ' 'env -iS "dotnet build" src'
expect_blocked 'after env -S without the blank' ' scripts/verify.sh build ' 'env -u X -S"dotnet build"'
expect_blocked 'after command --' ' scripts/verify.sh build ' 'command -- dotnet build'
expect_blocked 'a tool by its path below ~' ' scripts/verify.sh build ' 'A=1 ~/.dotnet/dotnet build'
expect_blocked 'a tool by a path in a variable' ' scripts/verify.sh build ' '"$DOTNET_ROOT/dotnet" build'
expect_blocked 'a script read into the shell' ' scripts/verify.sh docs ' '. scripts/docs-guard.sh'
expect_blocked 'the same with source' ' scripts/verify.sh docs ' 'source scripts/docs-guard.sh'
expect_blocked 'a path after a flag without a value' "$repo/scripts/verify.sh build " "dotnet build -nologo $repo/src" "$tmp"
expect_blocked 'a path after an MSBuild flag without a value' "$repo/scripts/verify.sh build " "dotnet build --tl $repo/src" "$tmp"
expect_blocked 'a path after a long one' "$repo/scripts/verify.sh build " "dotnet build --force $repo/src" "$tmp"

expect_blocked 'after a cd in a group before a pipe' ' scripts/verify.sh build ' "{ cd $tmp && ls; } | cat; dotnet build"
expect_blocked 'after one in a group that reads a pipe' ' scripts/verify.sh build ' "ls | { ls; cd $tmp; }; dotnet build"
expect_blocked 'after one in a loop that reads a pipe' ' scripts/verify.sh build ' "ls | while read -r x; do cd $tmp; done; dotnet build"
expect_blocked 'after one in a loop before a pipe' ' scripts/verify.sh build ' "for x in 1; do cd $tmp; done | cat; dotnet build"
expect_blocked 'after one in a condition before a pipe' ' scripts/verify.sh build ' "if true; then cd $tmp; fi | cat; dotnet build"
expect_blocked 'after one in nested groups before a pipe' ' scripts/verify.sh build ' "{ ls; { cd $tmp; } } | cat; dotnet build"
expect_blocked 'after one in a group in the background' ' scripts/verify.sh build ' "{ cd $tmp; ls; } & dotnet build"
expect_blocked 'after a list with a group in the background' ' scripts/verify.sh build ' "cd $tmp && { ls; } && ls & dotnet build"
expect_blocked 'after a list that ends in a group in the background' ' scripts/verify.sh build ' "cd $tmp && { ls; } & dotnet build"
expect_blocked 'after a cd in a group' "$other/scripts/verify.sh build " "{ cd $other/src; ls | cat; }; dotnet build"

expect_blocked 'after a heredoc whose end is indented by tabs' ' scripts/verify.sh build ' $'cat <<-E\n\thello\n\tE\ndotnet build'
expect_blocked 'after a redirect to a named descriptor' ' scripts/verify.sh build ' '{log}>x dotnet build'

expect_blocked 'after a test' ' scripts/verify.sh build ' '[[ $x =~ ^(a|b)$ && -f y ]] && dotnet build'
expect_blocked 'after one that a ; ends' ' scripts/verify.sh build ' 'if [[ -f y ]]; then dotnet build; fi'
expect_blocked 'after one over two lines' ' scripts/verify.sh build ' $'[[ a &&\n b ]]\ndotnet build'
expect_blocked 'after [[ as an argument' ' scripts/verify.sh build ' 'echo [[ a; dotnet build'
expect_blocked 'in an arm of a case' ' scripts/verify.sh build ' 'case $x in a|b) dotnet build ;; esac'
expect_blocked 'in its second arm' ' scripts/verify.sh build ' 'case $x in a) ls ;; (b) dotnet build ;; esac'
expect_blocked 'after a case in an arm' ' scripts/verify.sh build ' 'case $x in a) case $y in b) ls ;; esac; dotnet build ;; esac'
expect_blocked 'after a case' ' scripts/verify.sh build ' $'case $x in\n  a) ls ;;\nesac\ndotnet build'
expect_blocked 'after a case in a substitution' ' scripts/verify.sh build ' 'x=$(cd /; case a in b) ls;; esac); dotnet build'
expect_blocked 'in a substitution in an array' ' scripts/verify.sh build ' 'x=(a $(dotnet build))'
expect_blocked 'after an array' ' scripts/verify.sh build ' $'x=(a\nb) dotnet build'

expect_blocked 'several commands given to pnpm exec' ' scripts/verify.sh ui-test ' 'pnpm exec -c "cd . && vitest run"'
expect_blocked 'the same as several words' ' scripts/verify.sh ui-lint ' 'pnpm exec --shell-mode echo x ";" eslint .'
expect_blocked 'the same with the flag first' "$other/scripts/verify.sh ui-lint " "pnpm --dir $other/src/Anichron.UI -c exec 'ls; eslint .'"
expect_blocked 'several given to pnpm dlx' ' scripts/verify.sh ui-lint ' 'pnpm dlx -c "echo x; eslint ."'
expect_blocked 'one given to pnpm exec' ' scripts/verify.sh ui-test ' 'pnpm exec -c "vitest run"'

expect_blocked 'one given to pnpm exec in every package' ' scripts/verify.sh ui-lint ' 'pnpm -rc exec "echo x; eslint ."'

expect_blocked 'after a pushd' "$repo/scripts/verify.sh build " "pushd $repo/src && dotnet build" "$tmp"
expect_blocked 'after a pushd and back' ' scripts/verify.sh build ' "pushd $tmp; ls; popd; dotnet build"
expect_blocked 'after two and back' "$other/scripts/verify.sh build " "pushd $other/src; pushd $tmp; popd; dotnet build"
expect_blocked 'after a pushd that swaps' ' scripts/verify.sh build ' "pushd $tmp; pushd; dotnet build"
expect_blocked 'after a pushd in a subshell, and back out' ' scripts/verify.sh build ' "(pushd $tmp); dotnet build"
expect_blocked 'after a pushd before a pipe' ' scripts/verify.sh build ' "pushd $tmp | cat; dotnet build"
expect_blocked 'after popd with nothing to go back to' ' scripts/verify.sh build ' 'popd; dotnet build'
expect_blocked 'after pushd -n' ' scripts/verify.sh build ' "pushd -n $tmp; dotnet build"
expect_blocked 'after builtin cd' "$repo/scripts/verify.sh build " "builtin cd $repo/src && dotnet build" "$tmp"
expect_blocked 'after env -C' "$repo/scripts/verify.sh build " "env -C $repo/src dotnet build" "$tmp"
expect_blocked 'after env --chdir=' "$other/scripts/verify.sh build " "env --chdir=$other/src A=1 dotnet build"
expect_blocked 'after env -C and -S' "$other/scripts/verify.sh build " "env -iC $other/src -S 'dotnet build'"
expect_blocked 'after a command with env -C' ' scripts/verify.sh build ' "env -C $tmp ls; dotnet build"

for run in 'dotnet tool exec' 'dotnet tool execute' 'dotnet dnx' dnx; do
  expect_blocked "Stryker through $run" ' scripts/verify.sh mutation ' "$run dotnet-stryker"
  expect_blocked "the same with flags and a version" ' scripts/verify.sh mutation ' "$run --yes --source x Dotnet-Stryker@4.8.1 -- --open-report"
  expect_blocked "the same with the version after it" ' scripts/verify.sh mutation ' "$run dotnet-stryker --version 4.8.1"
done
expect_blocked 'Stryker through dnx with flags and a version after it' ' scripts/verify.sh mutation ' 'dnx dotnet-stryker --yes --source x --version 4.8.1'
expect_blocked 'dnx in the message' 'Not directly: `dnx dotnet-stryker`' 'dnx dotnet-stryker'
expect_blocked 'Stryker as a local tool with a flag' ' scripts/verify.sh mutation ' 'dotnet tool run --allow-roll-forward dotnet-stryker'

expect_blocked 'a build with diagnostics' ' scripts/verify.sh build ' 'dotnet -d build'
expect_blocked 'a build on another runtime' ' scripts/verify.sh build ' 'dotnet --roll-forward Major build'
expect_blocked 'a watched test' ' scripts/verify.sh test ' 'dotnet watch test'
expect_blocked 'a watched test of one project' "$other/scripts/verify.sh test " "dotnet watch --project $other/src/Anichron.Core.Tests.Unit --quiet -- test"
expect_blocked 'a watched test in the message' 'Not directly: `dotnet watch --quiet test`' 'dotnet watch --quiet test'
expect_blocked 'a watched test project' ' scripts/verify.sh test ' 'dotnet watch --project src/Anichron.Core.Tests.Unit run'
expect_blocked 'the same without run' ' scripts/verify.sh test ' 'dotnet watch --project src/Anichron.Core.Tests.Unit'

expect_blocked 'the tests of node after a flag' ' scripts/verify.sh ui-tooling-tests ' 'node --test-reporter spec --test lint/guards.test.ts'
expect_blocked 'the same after an input type' ' scripts/verify.sh ui-tooling-tests ' 'node --input-type module --test lint'
expect_blocked 'the same after one with =' ' scripts/verify.sh ui-tooling-tests ' 'node --test-reporter=spec --no-warnings --test'

expect_blocked 'after a cd in a function' ' scripts/verify.sh build ' "f() { cd $tmp; }; dotnet build"
expect_blocked 'after one in a function with the keyword' ' scripts/verify.sh build ' "function f { cd $tmp; ls; }; dotnet build"
expect_blocked 'after one in a function with both' ' scripts/verify.sh build ' "function f() { cd $tmp; }"$'\n''dotnet build'
expect_blocked 'after one in a function over lines' ' scripts/verify.sh build ' "f()"$'\n'"{"$'\n'"cd $tmp"$'\n'"}"$'\n''dotnet build'
expect_blocked 'after one in a function whose body is a condition' ' scripts/verify.sh build ' "f() if ls; then cd $tmp; fi; dotnet build"
expect_blocked 'in the other branch of one with a cd' ' scripts/verify.sh build ' "if ls; then cd $tmp; else dotnet build; fi"
expect_blocked 'in a later branch' ' scripts/verify.sh build ' "if ls; then cd $tmp; elif dotnet build; then ls; fi"
expect_blocked 'in the other branch after a cd in the condition' "$other/scripts/verify.sh build " "if cd $other/src; then cd $tmp; else dotnet build; fi"
expect_blocked 'after a condition with a cd here in a branch before the last' "$repo/scripts/verify.sh build " "if ls; then cd $repo/src; else ls; fi; dotnet build" "$tmp"
expect_blocked 'after a condition that follows one with a cd' "$other/scripts/verify.sh build " "if ls; then cd $tmp; else ls; fi; cd $other/src; if ls; then ls; else ls; fi; dotnet build"
expect_blocked 'after a condition within the branch' ' scripts/verify.sh build ' "if ls; then if ls; then cd $tmp; fi; else dotnet build; fi"

expect_blocked 'the version flag of another tool' ' scripts/verify.sh build ' 'dotnet build -v q'

# expect_within <ms> <name> <command>: the CPU time the hook takes to read it.
expect_within() {
  local took
  took=$({ LC_ALL=C TIMEFORMAT='%U %S'; time hook "$3" >/dev/null 2>&1; } 2>&1 | awk '{ print int(($1 + $2) * 1000) }')
  if [ "$took" -lt "$1" ]; then pass "$2"; else fail "$2" "under $1 ms of CPU time" "$took ms"; fi
}

long=$(printf 'echo "a line of text, number %s"\n' {1..2000})
expect_blocked 'after 60,000 characters' ' scripts/verify.sh build ' "$long"$'\ndotnet build'
expect_within 2500 'and well inside its limit' "$long"$'\ndotnet build'

many=$(printf '(cd src && ls)\n%.0s' {1..500})
expect_within 1000 '500 cds are well inside it too' "$many"$'\ndotnet restore'

cp -R "$repo" "$tmp/older-table"
echo '{"checks": []}' >"$tmp/older-table/scripts/verification.json"
expect_blocked 'after a call in a checkout that lists fewer' ' scripts/verify.sh build ' "(cd $tmp/older-table && dotnet build); dotnet build"

mkdir "$tmp/tools"
printf '#!/bin/sh\necho "awk ran" >&2\nexit 1\n' >"$tmp/tools/awk"
chmod +x "$tmp/tools/awk"
out=$(PATH="$tmp/tools:$PATH" hook 'ls -la; git status'); status=$?
assert_eq 'a command that names no tool is not read word by word' '0:' "$status:$out"
out=$(PATH="$tmp/tools:$PATH" hook 'ls; dotnet restore' 2>&1)
assert_contains 'one that names a tool is' 'awk ran' "$out"

# Three broken awks: tools' fails at once, partial's stops after the first command
# and still exits 0, and inner's fails only on a text that starts with ls.
real_awk=$(command -v awk)
mkdir "$tmp/partial" "$tmp/inner"
printf '#!/bin/sh\n"%s" "$@" | LC_ALL=C tr "\\001" "\\n" | LC_ALL=C sed "/^c/q" | LC_ALL=C tr "\\n" "\\001"\n' "$real_awk" >"$tmp/partial/awk"
printf '#!/bin/sh\ntext=$(cat)\ncase "$text" in ls*) exit 1 ;; esac\nprintf "%%s\\n" "$text" | "%s" "$@"\n' "$real_awk" >"$tmp/inner/awk"
chmod +x "$tmp/partial/awk" "$tmp/inner/awk"

# with_awk <tools|partial|inner> <hook> <command>: runs the hook with that awk.
with_awk() {
  jq -n --arg c "$3" --arg d "$repo" '{tool_name: "Bash", session_id: "awk", cwd: $d, tool_input: {command: $c}}' |
    PATH="$tmp/$1:$PATH" TMPDIR="$tmp" "$here/$2.sh"
}
unread='could not read the command. Try again'
for broken in tools partial; do
  assert_exit "verify-guard.sh blocks what it could not read ($broken)" 2 "$unread" with_awk "$broken" verify-guard 'ls; dotnet build'
  assert_exit "issue-label-guard.sh blocks it too ($broken)" 2 "$unread" with_awk "$broken" issue-label-guard 'ls; gh issue create --title A'
  out=$(with_awk "$broken" graph-hint 'grep -rn IProxyStore src; ls' 2>/dev/null); status=$?
  assert_eq "graph-hint.sh stays silent ($broken)" '0:' "$status:$out"
done
for command in 'bash -c "ls; dotnet build"' 'eval "ls; dotnet build"' 'bash -c "eval \"ls; dotnet build\""'; do
  assert_exit "blocks a text inside that it could not read: $command" 2 "$unread" with_awk inner verify-guard "$command"
done
assert_output 'and reads another text with the same awk' 0 '' with_awk inner verify-guard 'bash -c "dotnet restore"'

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

expect_blocked 'the E2E stack in another context' ' scripts/verify.sh e2e ' 'docker --context x compose -f src/docker-compose.e2e.yml up'
expect_blocked 'the E2E stack with flags of docker' ' scripts/verify.sh e2e ' 'docker -D --log-level=debug -H tcp://x compose -f src/docker-compose.e2e.yml up'
expect_blocked 'the E2E stack by COMPOSE_FILE' ' scripts/verify.sh e2e ' 'COMPOSE_FILE=src/docker-compose.e2e.yml docker compose up'
expect_blocked 'the same among others, through env' "$other/scripts/verify.sh e2e " "env COMPOSE_FILE=$tmp/loose.yml:$other/src/docker-compose.e2e.yml docker-compose -p mine up -d"
expect_blocked 'the same through bash -c' ' scripts/verify.sh e2e ' "COMPOSE_FILE=src/docker-compose.e2e.yml bash -c 'docker compose up'"
expect_blocked 'it in the message' 'Not directly: `docker compose up`' 'COMPOSE_FILE=src/docker-compose.e2e.yml docker compose up'

for verb in 'logs anichron-api' ps 'down --volumes'; do expect_allowed "the E2E stack with $verb" "$stack $verb"; done
expect_allowed 'the development stack' 'docker compose -f src/docker-compose.yml up'
expect_allowed 'a script that starts its own E2E stack' 'scripts/upgrade-check.sh --from HEAD anichron-api:local anichron-worker:local'
expect_allowed 'a checkout without verify.sh' 'dotnet build' "$older"
expect_allowed 'a cd into one' "cd $older && dotnet build"
expect_allowed 'its files from here' "shellcheck $older/scripts/docs-guard.sh"
expect_allowed 'a file outside every checkout' "shellcheck $tmp/loose.sh"
expect_allowed 'a directory outside every checkout' 'dotnet build' "$tmp"
expect_allowed 'verify.sh itself' 'scripts/verify.sh test src/Anichron.Core.Tests.Unit -- --filter-class A'
expect_allowed 'verify.sh with a script test' 'scripts/verify.sh script-tests scripts/issue-readiness.test.sh'
expect_allowed 'the same by its absolute path, from bash' "bash $repo/scripts/verify.sh script-tests scripts/a.test.sh"
expect_allowed 'verify.sh with files of several kinds' 'scripts/verify.sh shellcheck scripts/docs-guard.sh scripts/a.test.sh'
expect_allowed 'verify.sh with a tool in its flags' 'scripts/verify.sh ui-test -- -t "pnpm test"'
expect_allowed 'another script that reads a script test' 'scripts/changed-areas.sh scripts/a.test.sh'
expect_allowed 'a cd outside every checkout in the same subshell' "(cd $tmp && dotnet build)"
expect_allowed 'a new project outside every checkout' "mkdir $tmp/new && cd $tmp/new && dotnet new console && dotnet build"
expect_allowed 'a project outside every checkout after a flag' "dotnet build --no-restore $tmp"
expect_allowed 'dotnet run with a test project as an argument' 'dotnet run --project src/Anichron.Tools -- Foo.Tests.Unit'
expect_allowed 'a cd home' 'cd && dotnet build'
expect_allowed 'a tool in a comment' $'ls # then dotnet build\n# dotnet test'
expect_allowed 'a tool in a heredoc inside a substitution' $'git commit -m "$(cat <<\'E\'\nIt\'s run by\ndotnet build\nE\n)"'
expect_allowed 'a tool in a heredoc ended by a quoted word' $'cat > notes.md <<"A-B"\ndotnet build\nA-B'
expect_allowed 'npm install' 'npm --prefix src/Anichron.UI install'
expect_allowed 'pnpm with a filter and another script' 'pnpm --filter test dev'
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
expect_allowed 'a syntax check of a script' 'bash -n scripts/docs-guard.sh'
expect_allowed 'one with other flags' 'bash -un scripts/docs-guard.sh'
expect_allowed 'a tool in a pattern' '[[ $x =~ ^(shellcheck|actionlint)$ ]]'
expect_allowed 'one across lines' $'[[ $x == a ||\n shellcheck == $x ]]'
expect_allowed 'a tool in the pattern of a case' $'case $x in\n  shellcheck|actionlint) echo yes ;;\n  prettier | tsc) echo no ;;\nesac'
expect_allowed 'a tool in an array' $'tools=(shellcheck actionlint)\ntools+=(\n  tsc # a comment\n  prettier\n)'
for call in 'shellcheck -V' 'actionlint -version' 'tsc -v' 'npx prettier -v' 'pnpm exec eslint -v' 'prettier --find-config-path a.ts'; do expect_allowed "$call" "$call"; done
expect_allowed "a service named after a verb in the E2E stack's logs" "$stack logs up"
expect_allowed 'npm with a value and another script' 'npm --cache test run dev'
expect_allowed 'a cd elsewhere in the background with its call' "cd $tmp && dotnet build & ls"
expect_allowed 'a cd elsewhere in a subshell that reads a pipe' "ls | (cd $tmp; dotnet build)"
expect_allowed 'a cd elsewhere in a group' "{ cd $tmp; ls; }; dotnet build"
expect_allowed 'a cd elsewhere before a group with a background job' "cd $tmp && { ls & dotnet build; }"
expect_allowed 'another command given to npx' 'npx -p typescript -c "ls"'
expect_allowed 'where a tool is' 'command -v shellcheck'
expect_allowed 'an output directory after a flag with a value, from outside' "dotnet build --output $repo/src" "$tmp"
expect_allowed 'reading a script' 'cat scripts/mutation-changed.sh'
expect_allowed 'a pushd elsewhere' "pushd $tmp && dotnet build"
expect_allowed 'a builtin cd elsewhere' "builtin cd $tmp && dotnet build"
expect_allowed 'env -C elsewhere' "env -C $tmp dotnet build"
expect_allowed 'env --chdir elsewhere' "env -i --chdir $tmp dotnet build"
expect_allowed 'a pushd elsewhere in a subshell' "(pushd $tmp; dotnet build)"
expect_allowed 'a cd elsewhere in a function with its call' "f() { cd $tmp; dotnet build; }"
expect_allowed 'a cd elsewhere in the branch of its call' "if ls; then cd $tmp; dotnet build; else ls; fi"
expect_allowed 'a cd elsewhere in a branch before the last' "if ls; then cd $tmp; else exit 1; fi; dotnet build"
expect_allowed 'a cd elsewhere in a condition' "if cd $tmp; then dotnet build; fi"
expect_allowed 'a cd elsewhere after a subshell in a condition' "if (ls); then cd $tmp; fi; dotnet build"
expect_allowed 'another command given to pnpm exec' 'pnpm exec -c "ls; echo eslint"'
expect_allowed 'another tool through dnx' 'dnx dotnet-ef migrations list'
expect_allowed 'a watched host' 'dotnet watch --project src/Anichron.API run'
expect_allowed 'the development stack in another context' 'docker --context x compose -f src/docker-compose.yml up'
expect_allowed 'the development stack with -f over COMPOSE_FILE' 'COMPOSE_FILE=src/docker-compose.e2e.yml docker compose -f src/docker-compose.yml up'
expect_allowed 'a script node runs with --test' 'node build.mjs --test'

mkdir "$tmp/old-bash"
cp "$here"/{verify-guard,issue-label-guard,dod-reviewer-bash,graph-hint,command-words,state-labels}.sh "$here/verification.json" "$tmp/old-bash/"
sed 's/BASH_VERSINFO\[0\] \* 100/300/' "$here/command-words.sh" >"$tmp/old-bash/command-words.sh"
for guard in verify-guard issue-label-guard dod-reviewer-bash; do
  assert_exit "$guard.sh refuses under a bash that is too old" 2 'brew install bash' "$tmp/old-bash/$guard.sh" <<<'{"tool_name": "Bash", "tool_input": {"command": "ls"}}'
done
assert_output 'graph-hint.sh stays silent under it' 0 '' "$tmp/old-bash/graph-hint.sh" <<<'{"tool_name": "Bash", "tool_input": {"command": "grep -rn IProxyStore src"}}'

out=$(echo 'not json' | "$script" 2>&1); status=$?
assert_eq 'malformed input passes' '0:' "$status:$out"
out=$(jq -n '{tool_name: "Read", tool_input: {file_path: "x"}}' | "$script" 2>&1); status=$?
assert_eq 'another tool passes' '0:' "$status:$out"

finish_tests
