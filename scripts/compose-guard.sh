#!/usr/bin/env bash
# Usage: scripts/compose-guard.sh [dir]
#
# Resolves docker-compose.yml, docker-compose.device.yml, the device file under
# docker-compose.nas.yml, docker-compose.release.yml and docker-compose.e2e.yml,
# in <dir> (default: src/) with `docker compose config`, every variable that has
# no default set to a placeholder and no .env read. Then checks:
#   - every port the base, device, release or E2E file publishes binds loopback
#     (127.0.0.1 or ::1), never every interface;
#   - every service of docker-compose.yml sets a log size limit (max-size);
#   - the API, migrate and Worker drop every capability, add none back, are not
#     privileged and set no-new-privileges, in every file (the release file's
#     by matching the base file's);
#   - WORKER_RUN_AS sets docker-compose.yml's Worker user, its image's when empty,
#     and is in its environment, where docs/self-hosting.md's chown reads it;
#   - the device file's branch run (DEVICE_API_IMAGE set) against its edge run
#     (unset): the database mounts no volume, and a tmpfs where edge mounts its
#     volume; the API and Worker share one proxies volume, and not edge's;
#   - a run of `scripts/testbed.sh check` (TESTBED_DIR and DEVICE_WORKER_IMAGE set
#     too) binds only its own folder on the API and Worker, and the Worker runs
#     the given image;
#   - under the NAS override, the API and Worker keep the testbed's bind and add
#     a read-only rslave bind at /data/originals/nas, and the Worker restarts;
#   - the release file is a project of its own, on a port neither other file
#     publishes. Its services are docker-compose.yml's, each the same but for
#     its container name, restarts, devices and their group, ports, mounts, and
#     the Worker's user and root path. Its volumes are its own: the database
#     keeps one where the base file does, and the API and Worker share one for
#     proxies and mount one library, read-only at the Worker's root path.
#
# Exit 0: all resolve, publish on loopback only, limit every base service's
# logs, restrict the hosts, a branch run is throwaway, a check keeps to its folder, and
# the NAS override and the release file are as above.
# Exit 1: the reasons on stderr.
set -uo pipefail

dir="${1:-$(cd "$(dirname "${BASH_SOURCE[0]}")/../src" && pwd)}"
base="$dir/docker-compose.yml"
device="$dir/docker-compose.device.yml"
nas="$dir/docker-compose.nas.yml"
release="$dir/docker-compose.release.yml"
e2e="$dir/docker-compose.e2e.yml"
problems=()

unset DEVICE_API_IMAGE DEVICE_WORKER_IMAGE TESTBED_DIR WORKER_RUN_AS
while read -r name; do
  export "$name=/placeholder"
done < <(grep -ohE '\$\{[A-Z_]+\}' "$base" "$device" "$nas" "$release" "$e2e" | tr -d '${}' | sort -u)

# config <file> [args...]
config() {
  docker compose --env-file /dev/null -f "$1" config "${@:2}"
}

# config_nas [args...]: the device file under the NAS override.
config_nas() {
  docker compose --env-file /dev/null -f "$device" -f "$nas" config "$@"
}

for file in "$base" "$device" "$release" "$e2e"; do
  config "$file" --quiet || problems+=("$(basename "$file") does not resolve")
done
config_nas --quiet || problems+=("$(basename "$nas") does not resolve over the device file")

if [ "${#problems[@]}" -eq 0 ]; then
  main="$(config "$base" --format json)" && edge="$(config "$device" --format json)" && branch="$(DEVICE_API_IMAGE=anichron-api:branch config "$device" --format json)" \
    && check="$(DEVICE_API_IMAGE=anichron-api:branch DEVICE_WORKER_IMAGE=anichron-worker:branch TESTBED_DIR=/check config "$device" --format json)" \
    && share="$(config_nas --format json)" && last="$(config "$release" --format json)" && e2e_run="$(config "$e2e" --format json)" \
    && run_as="$(WORKER_RUN_AS=1026:100 config "$base" --format json)" \
    || problems+=('the compose files do not resolve as JSON')
fi

checks='
  def published($c; $file):
    $c.services | to_entries[] | .key as $s | .value.ports[]?
    | select((.host_ip // "") | IN("127.0.0.1", "::1") | not)
    | "\($file) publishes \($s)'"'"'s port \(.target) on \(.host_ip // "every interface")";
  def restricted($c; $file):
    ("anichron-api", "anichron-migrate", "anichron-worker") as $s
    | $c.services[$s]
    | (if any(.cap_drop[]?; . == "ALL") and (.cap_add // []) == [] and .privileged != true then empty
       else "\($file) lets \($s) keep capabilities" end),
      ([.security_opt[]? | select(startswith("no-new-privileges"))]
        | if length > 0 and all(IN("no-new-privileges", "no-new-privileges:true")) then empty
       else "\($file) lets \($s) gain privileges" end);
  def db($c): $c.services["anichron-db"].volumes // [];
  def proxies($c; $s): [$c.services[$s].volumes[]? | select(.target == "/data/proxies") | .source][0];
  ([db($edge)[] | select(.type == "volume") | .target]) as $kept
  | ([db($branch)[] | select(.type == "tmpfs") | .target] + ($branch.services["anichron-db"].tmpfs // [])) as $tmpfs
  | proxies($branch; "anichron-api") as $api
  | proxies($branch; "anichron-worker") as $worker
  | [proxies($edge; "anichron-api"), proxies($edge; "anichron-worker")] as $edges
  | published($main; "docker-compose.yml"),
    ($main.services | to_entries[] | select(.value.logging.options["max-size"] == null) | "docker-compose.yml sets no log limit on \(.key)"),
    (if ($main.services["anichron-worker"].user // "") != "" then "docker-compose.yml sets the Worker'"'"'s user without WORKER_RUN_AS" else empty end),
    (if $run_as.services["anichron-worker"].user != "1026:100" then "docker-compose.yml'"'"'s Worker does not run as WORKER_RUN_AS" else empty end),
    (if $run_as.services["anichron-worker"].environment.WORKER_RUN_AS != "1026:100" then "docker-compose.yml'"'"'s Worker does not get WORKER_RUN_AS in its environment, where the documented chown reads it" else empty end),
    published($edge; "docker-compose.device.yml"),
    published($e2e_run; "docker-compose.e2e.yml"),
    restricted($main; "docker-compose.yml"),
    restricted($edge; "docker-compose.device.yml"),
    restricted($branch; "docker-compose.device.yml'"'"'s branch run"),
    restricted($share; "docker-compose.nas.yml"),
    restricted($e2e_run; "docker-compose.e2e.yml"),
    (if ($kept | length) == 0 then "an edge run keeps no database volume" else empty end),
    (if any(db($branch)[]; .type == "volume") then "a branch run mounts a volume on the database" else empty end),
    ($kept[] | select(. as $t | any($tmpfs[]; . == $t) | not) | "a branch run has no tmpfs at \(.) on the database"),
    (if $api == null or $api != $worker then "a branch run gives the API and Worker different proxies (\($api), \($worker))" else empty end),
    (if $api != null and any($edges[]; . == $api) then "a branch run uses edge'"'"'s proxies volume \($api)" else empty end),
    (("anichron-api", "anichron-worker") as $s
      | if [$check.services[$s].volumes[]? | select(.type == "bind") | .source] == ["/check"] then empty
        else "a check binds another folder than its own on \($s)" end),
    (if $check.services["anichron-worker"].image != "anichron-worker:branch" then "a check runs another Worker image than the one given" else empty end),
    (["anichron-api", "anichron-worker"][] as $s
      | [$share.services[$s].volumes[]? | select(.type == "bind")] as $binds
      | (if any($binds[]; .target == "/data/originals/nas" and .read_only == true and .bind.propagation == "rslave") | not
         then "the NAS override gives \($s) no read-only rslave bind at /data/originals/nas" else empty end),
        (if any($binds[]; .target == "/data/originals") | not then "the NAS override drops \($s)'"'"'s bind at /data/originals" else empty end)),
    (if ($share.services["anichron-worker"].restart // "no") == "no" then "the NAS override gives the Worker no restart policy" else empty end)'

release_checks='
  def free: ["container_name", "restart", "devices", "group_add", "ports", "volumes"];
  def alike: with_entries(select(.key | IN(free[]) | not))
    | if .environment then .environment |= with_entries(select(.key | IN("WORKER__USER", "WORKER__ROOTPATH") | not)) else . end;
  def ports($c): [$c.services[].ports[]?.published];
  def kept($c): [$c.services["anichron-db"].volumes[]? | select(.type == "volume") | .target];
  def proxies($s): [$last.services[$s].volumes[]? | select(.target == "/data/proxies") | .source][0];
  def library($s): [$last.services[$s].volumes[]? | select(.target != "/data/proxies") | {source, target, read_only}];
  ([$last.services[] | .environment.WORKER__ROOTPATH // empty][0]) as $root
  | ($last.services | to_entries[] | .key as $s | .value.ports[]? | select((.host_ip // "") | IN("127.0.0.1", "::1") | not)
      | "docker-compose.release.yml publishes \($s)'"'"'s port \(.target) on \(.host_ip // "every interface")"),
    (if $last.name == $main.name or $last.name == $edge.name then "the release file has no project of its own" else empty end),
    (ports($last)[] | select(IN((ports($main) + ports($edge))[])) | "the release file publishes port \(.), which another file does"),
    (($main.services | keys) - ($last.services | keys) | .[] | "the release file has no \(.)"),
    (($last.services | keys) - ($main.services | keys) | .[] | "the release file adds \(.)"),
    ($last.services | to_entries[] | .key as $s | .value
      | (if $main.services[$s] != null and alike != ($main.services[$s] | alike) then "the release file changes more of \($s) than it may" else empty end),
        (("container_name", "devices", "group_add") as $key | select(.[$key] != null) | "the release file keeps \($s)'"'"'s \($key)"),
        (select((.restart // "no") != "no") | "the release file restarts \($s)")),
    ($last.volumes | to_entries[] | select(.value.external == true or .value.name != "\($last.name)_\(.key)")
      | "the release file'"'"'s volume \(.key) is not its own"),
    (if kept($last) != kept($main) then "the release file keeps the database elsewhere" else empty end),
    (("anichron-api", "anichron-worker") as $s | library($s)
      | select(length != 1 or .[0].target != $root or .[0].read_only != true or . != library("anichron-api"))
      | "the release file gives \($s) no single read-only library at \($root)"),
    (if proxies("anichron-api") == null or proxies("anichron-api") != proxies("anichron-worker")
     then "the release file gives the API and Worker different proxies" else empty end)'

if [ "${#problems[@]}" -eq 0 ]; then
  found="$(jq -rn --argjson main "$main" --argjson edge "$edge" --argjson branch "$branch" --argjson check "$check" --argjson share "$share" --argjson run_as "$run_as" --argjson e2e_run "$e2e_run" "$checks")" || found='the resolved compose files could not be checked'
  [ -z "$found" ] || mapfile -t -O "${#problems[@]}" problems <<<"$found"
  found="$(jq -rn --argjson main "$main" --argjson edge "$edge" --argjson last "$last" "$release_checks")" || found='the resolved release file could not be checked'
  [ -z "$found" ] || mapfile -t -O "${#problems[@]}" problems <<<"$found"
fi

if [ "${#problems[@]}" -gt 0 ]; then
  printf 'compose-guard: %s\n' "${problems[@]}" >&2
  exit 1
fi
echo 'compose-guard: the compose files resolve, publish on loopback only, limit every log, restrict the hosts, a branch run is throwaway, a check keeps to its own folder, the NAS override binds the share, and the release file is the base file on throwaway state'
