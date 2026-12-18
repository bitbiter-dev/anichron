#!/usr/bin/env bash
# Usage: node-pins.sh [dockerfile] [nvmrc] [package-json]
#
# Exits 0 when every Node pin names one version (ADR 0024): each `FROM node:<v>`
# in the Dockerfile (default src/Anichron.API/Dockerfile), the .nvmrc (default
# src/Anichron.UI/.nvmrc) and devEngines.runtime.version in the package.json
# (default src/Anichron.UI/package.json), and that version lies in its
# engines.node range. Otherwise exits 1 and names each pin. The range must read
# `>=<min> <<max>`; any other shape, a missing file or a missing pin exits 2.
# The Docs job and the pre-commit hook run it.
set -euo pipefail

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
dockerfile="${1:-$root/src/Anichron.API/Dockerfile}"
nvmrc="${2:-$root/src/Anichron.UI/.nvmrc}"
package="${3:-$root/src/Anichron.UI/package.json}"

for file in "$dockerfile" "$nvmrc" "$package"; do
  if [ ! -f "$file" ]; then
    echo "$file does not exist" >&2
    exit 2
  fi
done

images=$(sed -nE 's/^FROM[[:space:]]+(.*[[:space:]])?node:([0-9][0-9.]*).*/\2/p' "$dockerfile")
nvm=$(tr -d '[:space:]' <"$nvmrc")
nvm="${nvm#v}"
runtime=$(jq -r 'if .devEngines.runtime.name == "node" then .devEngines.runtime.version // empty else empty end' "$package")
range=$(jq -r '.engines.node // empty' "$package")

[ -n "$images" ] || { echo "no FROM node:<version> in $dockerfile" >&2; exit 2; }
[ -n "$nvm" ] || { echo "$nvmrc is empty" >&2; exit 2; }
[ -n "$runtime" ] || { echo "no devEngines.runtime node version in $package" >&2; exit 2; }
if [[ ! "$range" =~ ^\>=([0-9][0-9.]*)\ +\<([0-9][0-9.]*)$ ]]; then
  echo "engines.node in $package is not '>=<min> <<max>': '$range'" >&2
  exit 2
fi
min="${BASH_REMATCH[1]}"
max="${BASH_REMATCH[2]}"

# not_after <a> <b>: a is the same version as b or an earlier one.
not_after() { [ "$(printf '%s\n%s\n' "$1" "$2" | sort -V | head -n 1)" = "$1" ]; }

if [ "$(printf '%s\n' "$images" "$nvm" "$runtime" | sort -u | wc -l)" -ne 1 ]; then
  echo "The Node pins differ; move them in one commit (ADR 0024):" >&2
  sed 's/^/  Dockerfile FROM node:/' <<<"$images" >&2
  echo "  .nvmrc $nvm" >&2
  echo "  devEngines.runtime.version $runtime" >&2
  exit 1
fi

if ! not_after "$min" "$runtime" || not_after "$max" "$runtime"; then
  echo "Node $runtime is outside engines.node '$range' in $package." >&2
  exit 1
fi
