#!/usr/bin/env bash
# Usage: scripts/release-version.sh <tag>
#
# Prints the version a release tag's images carry: the tag, vX.Y.Z or
# vX.Y.Z-LABEL.N, without its v.
#
# Exit: 0 printed; 1 <tag> is not vX.Y.Z or vX.Y.Z-LABEL.N; 2 usage.
set -euo pipefail

[ "$#" -eq 1 ] || { echo 'usage: scripts/release-version.sh <tag>' >&2; exit 2; }
number='(0|[1-9][0-9]*)'
[[ "$1" =~ ^v$number\.$number\.$number(-[a-z]+\.[1-9][0-9]*)?$ ]] \
  || { echo "$1 is not vX.Y.Z or vX.Y.Z-LABEL.N" >&2; exit 1; }
printf '%s\n' "${1#v}"
