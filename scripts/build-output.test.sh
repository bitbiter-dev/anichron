#!/usr/bin/env bash
# Tests for where src/Directory.Build.props puts a build's output.
# Run: scripts/verify.sh script-tests scripts/build-output.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
src="$(cd "$here/../src" && pwd)"
export DOTNET_CLI_USE_MSBUILD_SERVER=0
unset ArtifactsPath

# output_paths [<variable>=<value>...]: a project's OutputPath and
# IntermediateOutputPath, as MSBuild evaluates them with those variables.
output_paths() {
  env "$@" dotnet msbuild "$src/Anichron.Core/Anichron.Core.csproj" -nologo \
    -getProperty:OutputPath -getProperty:IntermediateOutputPath |
    jq -r '.Properties | .OutputPath, .IntermediateOutputPath'
}

echo 'src/Directory.Build.props'

assert_eq 'a build writes to src/.artifacts' \
  "$(printf '%s\n' "$src/.artifacts/bin/Anichron.Core/debug/" "$src/.artifacts/obj/Anichron.Core/debug/")" \
  "$(output_paths)"
assert_eq 'one with ArtifactsPath in its environment writes there alone' \
  "$(printf '%s\n' "$src/.artifacts/mutation/bin/Anichron.Core/debug/" "$src/.artifacts/mutation/obj/Anichron.Core/debug/")" \
  "$(output_paths ArtifactsPath="$src/.artifacts/mutation")"

finish_tests
