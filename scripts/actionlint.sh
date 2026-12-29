#!/usr/bin/env bash
# Usage: scripts/actionlint.sh [<workflow>...]
#
# Runs actionlint, from PATH, on a copy of .github/ in which each pinned action
# is read as its major tag, the only name actionlint knows an action's inputs by
# (ADR 0024). <workflow> is a path from the checkout's top level; none for every
# one. The checkout stays as it is.
#
# Exit: actionlint's own.
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
copy=$(mktemp -d "${TMPDIR:-/tmp}/actionlint.XXXXXXXX")
trap 'rm -rf "$copy"' EXIT
cp -R .github "$copy/.github"
mkdir "$copy/.git"
for workflow in "$copy"/.github/workflows/*.yml; do
  sed -E 's/@[0-9a-f]{40} # (v[0-9]+)\..*$/@\1/' "$workflow" >"$workflow.tagged"
  mv "$workflow.tagged" "$workflow"
done
cd "$copy"
SHELLCHECK_OPTS=--severity=warning actionlint "$@"
