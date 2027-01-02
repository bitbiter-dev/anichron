#!/usr/bin/env bash
# Tests for compose-guard.sh. Run: scripts/verify.sh script-tests scripts/compose-guard.test.sh
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
source "$here/test-lib.sh"
script="$here/compose-guard.sh"
src="$here/../src"
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# fixture <sed script for the device file> [for the base file] [for the NAS override] [for the release file] [for the E2E file]:
# copies of the real files, edited.
fixture() {
  rm -rf "$work/src"
  mkdir -p "$work/src"
  sed -e "$1" "$src/docker-compose.device.yml" >"$work/src/docker-compose.device.yml"
  sed -e "${2:-}" "$src/docker-compose.yml" >"$work/src/docker-compose.yml"
  sed -e "${3:-}" "$src/docker-compose.nas.yml" >"$work/src/docker-compose.nas.yml"
  sed -e "${4:-}" "$src/docker-compose.release.yml" >"$work/src/docker-compose.release.yml"
  sed -e "${5:-}" "$src/docker-compose.e2e.yml" >"$work/src/docker-compose.e2e.yml"
}

# expect_fails <label> <stderr fragment>
expect_fails() { assert_exit "$1" 1 "$2" "$script" "$work/src"; }

echo 'compose-guard.sh'

out=$("$script" 2>&1); status=$?
if [ "$status" -eq 0 ]; then pass 'the real compose files pass'; else fail 'the real compose files pass' 'exit 0' "$status: $out"; fi

for setting in DEVICE_API_IMAGE=anichron-api:branch DEVICE_WORKER_IMAGE=anichron-worker:branch TESTBED_DIR=/elsewhere; do
  out=$(env "$setting" "$script" 2>&1); status=$?
  if [ "$status" -eq 0 ]; then pass "$setting in the environment changes nothing"; else fail "$setting in the environment changes nothing" 'exit 0' "$status: $out"; fi
done

fixture 's/\${DEVICE_WORKER_IMAGE:-\(.*\)}$/\1/'
expect_fails 'a check that ignores its Worker image' 'a check runs another Worker image than the one given'

fixture 's/source: \${TESTBED_DIR:-\(.*\)}$/source: \1/'
expect_fails "a check that binds the testbed's own folder" 'a check binds another folder than its own on anichron-worker'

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

fixture '' '/^      WORKER_RUN_AS: /d'
expect_fails 'a Worker whose environment lacks WORKER_RUN_AS' "docker-compose.yml's Worker does not get WORKER_RUN_AS in its environment"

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

fixture '' '' '' '' 's/^services:/services: [/'
expect_fails 'an E2E file that does not parse' 'docker-compose.e2e.yml does not resolve'

fixture '' '' '' '' 's/"127.0.0.1:\${E2E_PORT:-8443}:8443"/"${E2E_PORT:-8443}:8443"/'
expect_fails 'an E2E file publishing on every interface' "docker-compose.e2e.yml publishes anichron-tls's port 8443 on every interface"

# in_service <service> <sed command>: the command, on that service's block alone.
in_service() { printf '/^  %s:$/,/^  [a-z]/{%s\n}' "$1" "$2"; }

for service in anichron-api anichron-migrate anichron-worker; do
  fixture '' "$(in_service "$service" '/^    cap_drop:$/,/- ALL$/d')"
  expect_fails "a base $service that keeps its capabilities" "docker-compose.yml lets $service keep capabilities"

  fixture '' "$(in_service "$service" '/^    security_opt:$/,/- no-new-privileges:true$/d')"
  expect_fails "a base $service that may gain privileges" "docker-compose.yml lets $service gain privileges"

  for loss in 'cap_drop: !reset []|keep capabilities' 'cap_add: [CHOWN]|keep capabilities' 'privileged: true|keep capabilities' 'security_opt: !reset []|gain privileges' 'security_opt: ["no-new-privileges:false"]|gain privileges'; do
    edit="$(in_service "$service" "s/^    image: /    ${loss%|*}\\
&/")"
    fixture "$edit"
    expect_fails "a device $service with ${loss%|*}" "docker-compose.device.yml lets $service ${loss#*|}"
    fixture '' '' '' '' "$edit"
    expect_fails "an E2E $service with ${loss%|*}" "docker-compose.e2e.yml lets $service ${loss#*|}"
  done
done

fixture '' "$(in_service anichron-api 's/no-new-privileges:true/no-new-privileges:false/')"
expect_fails 'a base API with no-new-privileges off' 'docker-compose.yml lets anichron-api gain privileges'

fixture "$(in_service anichron-api 's/^    image: /    security_opt: ["${DEVICE_API_IMAGE:+no-new-privileges:false}"]\
&/')"
expect_fails 'a branch run whose API may gain privileges' "docker-compose.device.yml's branch run lets anichron-api gain privileges"

fixture '' '' 's/^    restart: unless-stopped$/&\
    cap_add: [SYS_ADMIN]/'
expect_fails 'a NAS override that adds a capability' 'docker-compose.nas.yml lets anichron-worker keep capabilities'

# release_fails <label> <stderr fragment> <sed script for the release file>
release_fails() {
  fixture '' '' '' "$3"
  expect_fails "$1" "$2"
}

release_fails 'a release file that does not parse' 'docker-compose.release.yml does not resolve' 's/^services:/services: [/'
release_fails 'a release file publishing the API on every interface' \
  "docker-compose.release.yml publishes anichron-api's port 8080 on every interface" 's/"127.0.0.1:8091:8080"/"8091:8080"/'
for port in 8080 8090; do
  release_fails "a release file on port $port" "the release file publishes port $port, which another file does" "s/:8091:/:$port:/"
done
release_fails 'a release file in the base project' 'the release file has no project of its own' '/^name:/d'
release_fails 'a release file without the Worker' 'the release file has no anichron-worker' '/^  anichron-worker:/,/^secrets:/{/^secrets:/!d;}'
release_fails 'a release file with another service' 'the release file adds extra' 's/^services:/services:\
  extra: { image: extra }/'
release_fails 'a release file with a setting of its own' 'the release file changes more of anichron-worker than it may' 's/- WORKER__USER=admin/&\
      - WORKER__MAXCONCURRENTFILES=1/'
release_fails 'a release file on another image' 'the release file changes more of anichron-migrate than it may' 's/service: anichron-migrate/&\
    image: other/'
release_fails 'a release file that drops a restriction' 'the release file changes more of anichron-migrate than it may' 's/service: anichron-migrate/&\
    security_opt: !reset []/'
release_fails 'a release file that wants the render node' "the release file keeps anichron-worker's devices" '/devices: !reset/d'
release_fails "a release file with the render node's group" "the release file keeps anichron-worker's group_add" '/group_add: !reset/d'
release_fails 'a release file whose container name is taken' "the release file keeps anichron-db's container_name" \
  '/^  anichron-db:/,/^  anichron-migrate:/{/container_name:/d;}'
release_fails 'a release file that restarts' 'the release file restarts anichron-api' '/^  anichron-api:/,/^  anichron-worker:/{/restart:/d;}'
release_fails "a release file on another project's volume" "the release file's volume proxies is not its own" \
  's/^  proxies:$/  proxies: { name: src_device_proxies }/'
release_fails 'a release file on a volume it did not make' "the release file's volume postgres is not its own" \
  's/^  postgres:$/  postgres: { external: true, name: anichron-release_postgres }/'
release_fails 'a release database that loses its data' 'the release file keeps the database elsewhere' \
  's#postgres:/var/lib/postgresql/data#postgres:/var/lib/postgresql/other#'
release_fails 'a release library that can be written' \
  'the release file gives anichron-worker no single read-only library at /data/originals/mira' 's/read_only: true/read_only: false/'
release_fails 'a release Worker reading elsewhere' \
  'the release file gives anichron-api no single read-only library at /data/originals/alice' 's#ROOTPATH=/data/originals/mira#ROOTPATH=/data/originals/alice#'
release_fails 'a release Worker with proxies of its own' 'the release file gives the API and Worker different proxies' 's#proxies:/data/proxies:rw#other:/data/proxies:rw#
s/^  proxies:$/&\
  other:/'

finish_tests
