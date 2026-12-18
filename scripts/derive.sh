#!/usr/bin/env bash
# Usage: scripts/derive.sh <schema|openapi> [--check]
#
# Regenerates a document derived from the code, and reports whether it changed:
#   schema    docs/schema.sql, the DDL `dotnet ef dbcontext script` emits from the
#             EF Core model (ADR 0004), COMMENTs included. Needs the restored
#             dotnet-ef manifest tool (`dotnet tool restore`) and a build of
#             Anichron.Core, since it runs --no-build. No database.
#   openapi   docs/openapi/v1.json, written by src/Anichron.OpenApiGenerator from
#             the API surface alone. No host, database or Docker.
# The derivation is written beside the target and only then moved over it, so a
# failed one leaves the target as it was. The schema's first line must be SQL:
# a dotnet-ef out of step with the runtime prints its notice on stdout
# (scripts/tool-versions.sh).
#
# --check   compares instead of writing, and prints the drift. CI runs it.
#
# Exit 0: regenerated, or current. Exit 1: stale, or the derivation failed.
# Exit 2: usage.
set -euo pipefail

usage() { echo 'usage: scripts/derive.sh <schema|openapi> [--check]' >&2; exit 2; }

[ "$#" -ge 1 ] && [ "$#" -le 2 ] || usage
kind="$1"
check=false
if [ "$#" -eq 2 ]; then
  [ "$2" = --check ] || usage
  check=true
fi

root=$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)
cd "$root"

derive_schema() {
  if ! dotnet tool run dotnet-ef -- --version >/dev/null 2>&1; then
    printf 'dotnet-ef is not available.\n' >&2
    printf 'It is a manifest tool: run `dotnet tool restore` first.\n' >&2
    return 1
  fi

  local out
  if ! out=$(dotnet ef dbcontext script --project src/Anichron.Core --no-build); then
    [ -n "$out" ] && printf '%s\n' "$out" >&2
    printf '\ndotnet ef failed. It runs with --no-build: if the build of Anichron.Core is missing or\n' >&2
    printf 'stale, run `dotnet build src/Anichron.Core` and try again.\n' >&2
    return 1
  fi

  # A read loop, not `grep | head`: head's early exit fails grep with SIGPIPE under pipefail.
  local first="" line
  while IFS= read -r line; do
    [ -z "${line//[[:space:]]/}" ] && continue
    first=$line
    break
  done <<< "$out"

  first="${first#"${first%%[![:space:]]*}"}"
  case "$first" in
    CREATE*|ALTER*|COMMENT*|DROP*|--*|START*|DO\ *) ;;
    *)
      printf 'dotnet ef emitted something that is not SQL as its first line:\n\n  %s\n\n' "$first" >&2
      printf 'Most likely the dotnet-ef version in .config/dotnet-tools.json no longer matches the\n' >&2
      printf 'runtime, and the mismatch notice is being written to stdout. Align them.\n' >&2
      return 1
      ;;
  esac

  printf '%s\n' "$out" > "$1"
}

derive_openapi() {
  dotnet run --project src/Anichron.OpenApiGenerator --no-launch-profile -v q -- "$root/$1" >/dev/null
}

case "$kind" in
  schema) target=docs/schema.sql source='the EF Core model' ;;
  openapi) target=docs/openapi/v1.json source='the API surface' ;;
  *) usage ;;
esac

mkdir -p "$(dirname "$target")"
# Beside the target, not in /tmp or `<(...)`: concurrent runs cannot collide, and diff gets a real path.
derived="$(dirname "$target")/.$(basename "$target").derived"
trap 'rm -f "$derived"' EXIT
"derive_$kind" "$derived"

if [ "$check" = true ]; then
  if ! drift=$(diff -u "$target" "$derived" 2>&1); then
    printf '%s is stale.\n\n' "$target" >&2
    printf '%s\n' "$drift" >&2
    printf '\nRun scripts/derive.sh %s and commit the result.\n' "$kind" >&2
    exit 1
  fi
  printf '%s is current.\n' "$target"
  exit 0
fi

mv "$derived" "$target"
printf '%s regenerated from %s.\n' "$target" "$source"

# `status --porcelain`, not `diff --quiet`, which reports no change for an untracked file.
if command -v git >/dev/null 2>&1 && git rev-parse --is-inside-work-tree >/dev/null 2>&1; then
  if [ -z "$(git status --porcelain -- "$target")" ]; then
    printf 'No change: the committed file already matched %s.\n' "$source"
  else
    printf 'The file CHANGED. Review and commit it:\n  git add %s && git commit\n' "$target"
  fi
fi
