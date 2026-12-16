#!/usr/bin/env bash
# Tests for compose-guard.sh. Run: scripts/compose-guard.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
script="$here/compose-guard.sh"
src="$here/../src"
failures=0
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }

# fixture <sed script for the device file> [sed script for the base file]: copies of the real files, edited.
fixture() {
  rm -rf "$work/src"
  mkdir -p "$work/src"
  sed -e "$1" "$src/docker-compose.device.yml" >"$work/src/docker-compose.device.yml"
  sed -e "${2:-}" "$src/docker-compose.yml" >"$work/src/docker-compose.yml"
}

# expect_fails <label> <stderr fragment>
expect_fails() {
  local out status
  out=$("$script" "$work/src" 2>&1); status=$?
  if [ "$status" -eq 1 ] && [[ "$out" == *"$2"* ]]; then pass "$1"; else fail "$1" "exit 1: $2" "$status: $out"; fi
}

echo 'compose-guard.sh'

out=$("$script" 2>&1); status=$?
if [ "$status" -eq 0 ]; then pass 'the real compose files pass'; else fail 'the real compose files pass' 'exit 0' "$status: $out"; fi

out=$(DEVICE_API_IMAGE=anichron-api:branch "$script" 2>&1); status=$?
if [ "$status" -eq 0 ]; then pass 'a DEVICE_API_IMAGE in the environment changes nothing'; else fail 'a DEVICE_API_IMAGE in the environment changes nothing' 'exit 0' "$status: $out"; fi

fixture 's/^services:/services: [/'
expect_fails 'a device file that does not parse' 'docker-compose.device.yml does not resolve'

fixture 's/service: anichron-api$/service: anichron-apii/'
expect_fails 'a device file whose extends names no service' 'docker-compose.device.yml does not resolve'

fixture '' 's/^services:/services: [/'
expect_fails 'a base file that does not parse' 'docker-compose.yml does not resolve'

fixture 's/\${DEVICE_API_IMAGE:+-throwaway}//'
expect_fails 'a branch run on the database volume' 'a branch run mounts a volume on the database'
expect_fails 'and with no tmpfs' 'a branch run has no tmpfs at /var/lib/postgresql/data on the database'

fixture ''
awk '{ print } /^        target: \/var\/lib\/postgresql\/data$/ { print "      - device_postgres:/var/lib/postgresql/other" }' \
  "$src/docker-compose.device.yml" >"$work/src/docker-compose.device.yml"
expect_fails 'a branch run with a volume beside its tmpfs' 'a branch run mounts a volume on the database'

fixture 's/target: \/var\/lib\/postgresql\/data$/target: \/var\/lib\/postgresql\/elsewhere/'
expect_fails 'a branch run whose tmpfs is not where edge keeps the data' 'a branch run has no tmpfs at /var/lib/postgresql/data'

fixture 's/device\${DEVICE_API_IMAGE:+_throwaway}_proxies/device_proxies/'
expect_fails "a branch run on edge's proxies" "a branch run uses edge's proxies volume device_proxies"

fixture 's/device\${DEVICE_API_IMAGE:+_throwaway}_proxies:\/data\/proxies:rw/device_proxies:\/data\/proxies:rw/'
expect_fails 'a branch run whose Worker keeps edge'"'"'s proxies' 'a branch run gives the API and Worker different proxies'

echo
if [ "$failures" -eq 0 ]; then
  echo 'all compose-guard tests passed'
else
  echo "$failures compose-guard test(s) failed"
  exit 1
fi
