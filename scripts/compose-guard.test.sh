#!/usr/bin/env bash
# Tests for compose-guard.sh. Run: scripts/compose-guard.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/compose-guard.sh"
src="$here/../src"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# fixture <sed script for the device file> [sed script for the base file] [sed script for the NAS override]:
# copies of the real files, edited.
fixture() {
  rm -rf "$work/src"
  mkdir -p "$work/src"
  sed -e "$1" "$src/docker-compose.device.yml" >"$work/src/docker-compose.device.yml"
  sed -e "${2:-}" "$src/docker-compose.yml" >"$work/src/docker-compose.yml"
  sed -e "${3:-}" "$src/docker-compose.nas.yml" >"$work/src/docker-compose.nas.yml"
}

# expect_fails <label> <stderr fragment>
expect_fails() { assert_exit "$1" 1 "$2" "$script" "$work/src"; }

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

fixture '' 's/"127.0.0.1:8080:8080"/"8080:8080"/'
expect_fails 'a base file publishing the API on every interface' "docker-compose.yml publishes anichron-api's port 8080 on every interface"

fixture '' 's/"127.0.0.1:8080:8080"/"0.0.0.0:8080:8080"/'
expect_fails 'a base file publishing the API on 0.0.0.0' "docker-compose.yml publishes anichron-api's port 8080 on 0.0.0.0"

fixture '' '/^  anichron-migrate:$/,/^  anichron-api:$/{/logging: \*logging/d;}'
expect_fails 'a base service without a log limit' 'docker-compose.yml sets no log limit on anichron-migrate'

fixture '' '/^    max-size:/d'
expect_fails 'a log setting without a size' 'docker-compose.yml sets no log limit on anichron-db'

fixture '' '/^    user: /d'
expect_fails 'a Worker that ignores WORKER_RUN_AS' "docker-compose.yml's Worker does not run as WORKER_RUN_AS"

fixture '' 's/^    user: .*/    user: "1026:100"/'
expect_fails 'a Worker user set without WORKER_RUN_AS' "docker-compose.yml sets the Worker's user without WORKER_RUN_AS"

fixture '' 's/"127.0.0.1:8080:8080"/"[::1]:8080:8080"/'
out=$("$script" "$work/src" 2>&1); status=$?
if [ "$status" -eq 0 ]; then pass 'a base file publishing on IPv6 loopback passes'; else fail 'a base file publishing on IPv6 loopback passes' 'exit 0' "$status: $out"; fi

fixture 's/"127.0.0.1:\${DEVICE_PORT:-8090}:8080"/"${DEVICE_PORT:-8090}:8080"/'
expect_fails 'a device file publishing the API on every interface' "docker-compose.device.yml publishes anichron-api's port 8080 on every interface"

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

fixture '' '' 's/^services:/services: [/'
expect_fails 'a NAS override that does not parse' 'docker-compose.nas.yml does not resolve over the device file'

fixture '' '' '/^  anichron-api:/,/^  anichron-worker:/s/- \*nas-share/- { <<: *nas-share, bind: { propagation: rprivate } }/'
expect_fails 'a NAS bind an unmount on the host never reaches' 'the NAS override gives anichron-api no read-only rslave bind at /data/originals/nas'

fixture '' '' '/^  anichron-worker:/,$s/- \*nas-share/- { <<: *nas-share, read_only: false }/'
expect_fails 'a NAS bind the Worker may write' 'the NAS override gives anichron-worker no read-only rslave bind at /data/originals/nas'

fixture '' '' '/^  anichron-api:/,/^  anichron-worker:/s/^    volumes:$/    volumes: !override/'
expect_fails "a NAS override replacing the API's volumes" "the NAS override drops anichron-api's bind at /data/originals"

fixture '' '' '/restart: unless-stopped/d'
expect_fails 'a NAS override without a restart policy' 'the NAS override gives the Worker no restart policy'

finish_tests
