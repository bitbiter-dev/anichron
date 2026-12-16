#!/usr/bin/env bash
# Usage: scripts/compose-guard.sh [dir]
#
# Resolves docker-compose.yml and docker-compose.device.yml in <dir> (default:
# src/) with `docker compose config`, every variable that has no default set to
# a placeholder and no .env read. Then checks the device file's branch run
# (DEVICE_API_IMAGE set) against its edge run (unset):
#   - the database mounts no volume, and a tmpfs where edge mounts its volume;
#   - the API and Worker share one proxies volume, and not edge's.
#
# Exit 0: both resolve and a branch run is throwaway. Exit 1: the reasons on stderr.
set -uo pipefail

dir="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../src" && pwd)}"
base="$dir/docker-compose.yml"
device="$dir/docker-compose.device.yml"
problems=()

unset DEVICE_API_IMAGE
while read -r name; do
  export "$name=/placeholder"
done < <(grep -ohE '\$\{[A-Z_]+\}' "$base" "$device" | tr -d '${}' | sort -u)

# config <file> [args...]
config() {
  docker compose --env-file /dev/null -f "$1" config "${@:2}"
}

for file in "$base" "$device"; do
  config "$file" --quiet || problems+=("$(basename "$file") does not resolve")
done

if [ "${#problems[@]}" -eq 0 ]; then
  edge="$(config "$device" --format json)" && branch="$(DEVICE_API_IMAGE=anichron-api:branch config "$device" --format json)" \
    || problems+=('docker-compose.device.yml does not resolve as JSON')
fi

# shellcheck disable=SC2016
checks='
  def db($c): $c.services["anichron-db"].volumes // [];
  def proxies($c; $s): [$c.services[$s].volumes[]? | select(.target == "/data/proxies") | .source][0];
  ([db($edge)[] | select(.type == "volume") | .target]) as $kept
  | ([db($branch)[] | select(.type == "tmpfs") | .target] + ($branch.services["anichron-db"].tmpfs // [])) as $tmpfs
  | proxies($branch; "anichron-api") as $api
  | proxies($branch; "anichron-worker") as $worker
  | [proxies($edge; "anichron-api"), proxies($edge; "anichron-worker")] as $edges
  | (if ($kept | length) == 0 then "an edge run keeps no database volume" else empty end),
    (if any(db($branch)[]; .type == "volume") then "a branch run mounts a volume on the database" else empty end),
    ($kept[] | select(. as $t | any($tmpfs[]; . == $t) | not) | "a branch run has no tmpfs at \(.) on the database"),
    (if $api == null or $api != $worker then "a branch run gives the API and Worker different proxies (\($api), \($worker))" else empty end),
    (if $api != null and any($edges[]; . == $api) then "a branch run uses edge'"'"'s proxies volume \($api)" else empty end)'

if [ "${#problems[@]}" -eq 0 ]; then
  found="$(jq -rn --argjson edge "$edge" --argjson branch "$branch" "$checks")" || found='the resolved device file could not be checked'
  [ -z "$found" ] || mapfile -t -O "${#problems[@]}" problems <<<"$found"
fi

if [ "${#problems[@]}" -gt 0 ]; then
  printf 'compose-guard: %s\n' "${problems[@]}" >&2
  exit 1
fi
echo 'compose-guard: both compose files resolve, and a branch run is throwaway'
