#!/usr/bin/env bash
# Tests for node-pins.sh. Run: scripts/verify.sh script-tests scripts/node-pins.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/node-pins.sh"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# dockerfile <version>...: one Node stage per version, beside a .NET one.
dockerfile() {
  {
    echo 'FROM mcr.microsoft.com/dotnet/aspnet:11.0-alpine AS base'
    for version in "$@"; do echo "FROM --platform=\$BUILDPLATFORM node:$version-alpine AS ui"; done
    echo 'RUN npm install --global pnpm@12.29.0'
  } >"$work/Dockerfile"
}

nvmrc() { printf '%s\n' "$1" >"$work/.nvmrc"; }

# package <runtime> [engines]
package() {
  jq -n --arg runtime "$1" --arg engines "${2:->=26.13.0 <27}" \
    '{engines: {node: $engines}, devEngines: {runtime: {name: "node", version: $runtime, onFail: "download"}}}' \
    >"$work/package.json"
}

run() { "$script" "$work/Dockerfile" "$work/.nvmrc" "$work/package.json"; }

echo "node-pins"

dockerfile 26.13.1; nvmrc 26.13.1; package 26.13.1
assert_output 'equal pins pass' 0 '' run

nvmrc v26.13.1
assert_output 'an .nvmrc with a leading v passes' 0 '' run

dockerfile 26.13.1; nvmrc 26.14.0; package 26.13.1
assert_exit 'an .nvmrc ahead of the others fails and names it' 1 '.nvmrc 26.14.0' run

dockerfile 26.14.0; nvmrc 26.13.1; package 26.13.1
assert_exit 'a Dockerfile ahead of the others fails and names it' 1 'Dockerfile FROM node:26.14.0' run

dockerfile 26.13.1; nvmrc 26.13.1; package 26.14.0
assert_exit 'a devEngines ahead of the others fails and names it' 1 'devEngines.runtime.version 26.14.0' run

dockerfile 26.13.1 26.14.0; nvmrc 26.13.1; package 26.13.1
assert_exit 'a second Node stage on another version fails' 1 'FROM node:26.14.0' run

dockerfile 26.13.1; echo 'FROM node:26.14.0 AS tools' >>"$work/Dockerfile"; nvmrc 26.13.1; package 26.13.1
assert_exit 'a stage without a platform is read too' 1 'FROM node:26.14.0' run

dockerfile 27.0.0; nvmrc 27.0.0; package 27.0.0
assert_exit 'a version at the range maximum fails' 1 "outside engines.node '>=26.13.0 <27'" run

dockerfile 26.12.9; nvmrc 26.12.9; package 26.12.9
assert_exit 'a version under the range minimum fails' 1 'Node 26.12.9 is outside' run

dockerfile 26.13.0; nvmrc 26.13.0; package 26.13.0
assert_output 'a version at the range minimum passes' 0 '' run

dockerfile 26.13.1; nvmrc 26.13.1; package 26.13.1 '^26.13.0'
assert_exit 'a range of another shape is refused' 2 "'^26.13.0'" run

dockerfile; nvmrc 26.13.1; package 26.13.1
assert_exit 'a Dockerfile without a Node stage is refused' 2 'no FROM node' run

dockerfile 26.13.1; nvmrc ''; package 26.13.1
assert_exit 'an empty .nvmrc is refused' 2 'is empty' run

dockerfile 26.13.1; nvmrc 26.13.1
jq -n '{engines: {node: ">=26.13.0 <27"}}' >"$work/package.json"
assert_exit 'a package without devEngines is refused' 2 'no devEngines' run

assert_exit 'a missing file is refused' 2 'does not exist' "$script" "$work/Dockerfile" "$work/missing" "$work/package.json"

finish_tests
