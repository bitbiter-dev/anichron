#!/usr/bin/env bash
# The scenarios' own check, a command of scripts/testbed.sh, which sources this
# file:
#   check <api-image> <worker-image>
#                       runs every scenario on the two images, built or published,
#                       and compares what each leaves with what it declares
#                       (SCENARIOS in tools/media/testbed.py):
#                         1. makes a throwaway folder with only the scenarios'
#                            files and starts the device compose on it, as a
#                            project of its own on a free port, the Worker
#                            looking for work every second;
#                         2. sets up the admin and mira and crawls;
#                         3. runs each scenario once, in the table's order, as
#                            the command of its name does, then its further crawls;
#                         4. after each, reads mira's day, Hidden, Removed and
#                            the crawl's result from the API, fetches each listed
#                            item's thumbnail and Live video, and reads her assets from the
#                            database.
#                       It never touches testbed/, its containers or
#                       `tailscale serve`, and removes everything it made on
#                       every way out.
# Exit: 0 every scenario is as declared; 1 the differences, each under its
# scenario's name, or the step that failed, then the stack's log; 2 usage.

: "${testbed:?set by scripts/testbed.sh}" "${knobs:?}" "${crawled:?}" "${base:?}" "${mira_passphrase:?}" "${crawl_result=}"
check_started=false
differences=""

# check_done: removes the stack and the folder; prints the differences first, and on a failure the stack's log.
check_done() {
  local code=$?
  trap - EXIT
  trap '' HUP INT TERM
  [ -z "$differences" ] || printf 'testbed: the scenarios left something else than they declare:\n%s' "$differences" >&2
  if $check_started; then
    [ "$code" -eq 0 ] || compose logs --no-color >&2 || true
    compose down --volumes --remove-orphans >/dev/null 2>&1 || say "could not remove the containers of $COMPOSE_PROJECT_NAME" >&2
  fi
  chmod -R u+rwX "$testbed" && rm -rf "$testbed"
  exit "$code"
}

# listed <token> <path> <item>: every item of a paged list, as one JSON array; <item> picks it from its row.
listed() {
  local page after="" items='[]'
  while :; do
    page="$(api GET "$2${after:+?after=$after}" "$1")" || die "cannot read $2: $page"
    items="$(jq -c --argjson items "$items" "\$items + [.items[] | $3]" <<<"$page")"
    after="$(jq -r '.next // empty | @uri' <<<"$page")"
    [ -n "$after" ] || break
  done
  printf '%s\n' "$items"
}

# unserved <token> <items>: the thumbnails and Live videos the items name that the API doesn't serve, as a JSON array.
unserved() {
  local url urls
  mapfile -t urls < <(jq -r '.[] | .proxies.thumbnail, .livePhotoVideoUrl | values' <<<"$2")
  for url in "${urls[@]}"; do
    curl -fsS -o /dev/null -H "Authorization: Bearer $1" "$base/$url" 2>/dev/null || printf '%s\n' "$url"
  done | jq -Rnc '[inputs]'
}

# snapshot <date>: what mira's library holds and shows, the last crawl's result with it, as JSON.
snapshot() {
  local token day hidden removed missing assets
  token="$(login mira "$mira_passphrase")" || die "cannot sign in as mira"
  day="$(api GET "/flashbacks/on-this-day?date=$1" "$token")" || die "cannot read the day $1: $day"
  day="$(jq -c '[.years[].assets[]]' <<<"$day")"
  hidden="$(listed "$token" /assets/hidden .asset)" || exit
  removed="$(listed "$token" /assets/soft-deleted .)" || exit
  missing="$(unserved "$token" "$(jq -nc --argjson a "$day" --argjson b "$hidden" --argjson c "$removed" '$a + $b + $c')")"
  read -r _ assets < <(sql mira '' count) || die "cannot reach the testbed's database"
  jq -nc --argjson assets "$assets" --argjson day "$day" --argjson hidden "$hidden" --argjson removed "$removed" \
    --argjson unserved "$missing" --argjson crawl "$crawl_result" \
    '{assets: $assets, day: $day, hidden: $hidden, removed: $removed, unserved: $unserved, crawl: $crawl}'
}

check() {
  local snapshots runs run name date crawls more found port admin
  use_folder "$(mktemp -d "${TMPDIR:-/tmp}/testbed-check.XXXXXXXX")"
  trap check_done EXIT
  trap 'exit 130' HUP INT TERM
  chmod 755 "$testbed"
  snapshots="$testbed/.check"
  mkdir "$snapshots"
  export COMPOSE_PROJECT_NAME="anichron-testbed-check-$$" TESTBED_DIR="$testbed" DEVICE_PORT=0 \
    DEVICE_API_IMAGE="$1" DEVICE_WORKER_IMAGE="$2"
  env_file
  echo Worker__WorkPollIntervalSeconds=1 >"$knobs"
  build_image
  generator generate --scenarios
  runs="$(generator runs)" || die "cannot list the scenarios"
  mapfile -t runs < <(jq -r '.[] | "\(.name) \(.date) \(.crawls)"' <<<"$runs")

  check_started=true
  start
  port="$(running_port)" || exit
  use_port "$port"
  setup_admin
  admin="$(need_admin)" || exit
  user "$admin" mira "$mira_passphrase"
  crawl
  mira_config >"$crawled"
  read -r _ date _ <<<"${runs[0]}"
  snapshot "$date" >"$snapshots/first.json"
  cp "$snapshots/first.json" "$snapshots/before.json"

  for run in "${runs[@]}"; do
    read -r name date crawls <<<"$run"
    scenario "$name"
    for ((more = 1; more < crawls; more++)); do
      jq -nc --argjson crawl "$crawl_result" '{crawl: $crawl}' >"$snapshots/before.json"
      crawl
    done
    snapshot "$date" >"$snapshots/now.json"
    found="$(generator judge "$name")" || die "cannot compare what $name left"
    [ -z "$found" ] || differences+="$found"$'\n'
    mv "$snapshots/now.json" "$snapshots/before.json"
  done

  [ -z "$differences" ] || exit 1
  say "all ${#runs[@]} scenarios left what they declare"
}
