#!/usr/bin/env bash
# Tests for mutation-targets.sh. Run: scripts/verify.sh script-tests scripts/mutation-targets.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/mutation-targets.sh"
work=$(mktemp -d "${TMPDIR:-/tmp}/mutation-targets-test.XXXXXXXX") \
  || { echo 'could not create a temp dir' >&2; exit 1; }
trap 'rm -rf "$work"' EXIT

src="$work/src"
mkdir -p "$src"
project() {
  mkdir -p "$src/$1"
  printf '<Project Sdk="Microsoft.NET.Sdk">\n  <PropertyGroup><TargetFramework>net11.0</TargetFramework>%s</PropertyGroup>\n</Project>\n' "$2" > "$src/$1/$1.csproj"
}
project Zeta '<IsMutationTarget>true</IsMutationTarget>'
project Alpha '<IsMutationTarget>True</IsMutationTarget>'
project Alpha.Tests.Unit '<IsTestCodeProject>True</IsTestCodeProject>'
project Helpers '<IsMutationTarget>false</IsMutationTarget>'
project Unset ''
project Tooling '<IsMutationTarget>true</IsMutationTarget><IsMutatedWeeklyOnly>True</IsMutatedWeeklyOnly>'
project Idle '<IsMutationTarget>false</IsMutationTarget><IsMutatedWeeklyOnly>true</IsMutatedWeeklyOnly>'
cat > "$src/Anichron.slnx" <<'XML'
<Solution>
  <Folder Name="/Solution Items/">
    <File Path="docker-compose.yml" />
  </Folder>
  <Project Path="Zeta/Zeta.csproj" />
  <Project Path="Alpha/Alpha.csproj" />
  <Project Path="Alpha.Tests.Unit/Alpha.Tests.Unit.csproj" />
  <Project Path="Helpers/Helpers.csproj" />
  <Project Path="Unset/Unset.csproj" />
  <Project Path="Tooling/Tooling.csproj" />
  <Project Path="Idle/Idle.csproj" />
</Solution>
XML

echo 'mutation-targets.sh'

out=$("$script" "$src" 2>&1); status=$?
assert_eq 'lists the non-test projects, each with its kind, sorted' \
  "$(printf 'target Alpha/Alpha.csproj\nopted-out Helpers/Helpers.csproj\nopted-out Idle/Idle.csproj\nweekly Tooling/Tooling.csproj\nopted-out Unset/Unset.csproj\ntarget Zeta/Zeta.csproj')" "$out"
assert_eq 'exits 0' 0 "$status"

calls="$work/calls"
fake_bin="$work/bin"
mkdir -p "$fake_bin"
printf '#!/usr/bin/env bash\necho "${DOTNET_CLI_USE_MSBUILD_SERVER:-unset} $1" >>"%s"\nexec %q "$@"\n' "$calls" "$(command -v dotnet)" >"$fake_bin/dotnet"
chmod +x "$fake_bin/dotnet"
PATH="$fake_bin:$PATH" "$script" "$src" >/dev/null 2>&1
assert_eq 'evaluates every project in one MSBuild process, without the MSBuild server' \
  '0 msbuild' "$(cat "$calls")"

printf '<Project>\n' > "$src/Helpers/Helpers.csproj"
out=$("$script" "$src" 2>&1); status=$?
assert_eq 'a project that cannot be evaluated exits 2' 2 "$status"
case "$out" in *'Helpers/Helpers.csproj'*) pass 'and is named' ;; *) fail 'and is named' 'Helpers/Helpers.csproj' "$out" ;; esac

out=$("$script" "$work/nowhere" 2>&1); status=$?
assert_eq 'a missing solution exits 2' 2 "$status"

finish_tests
