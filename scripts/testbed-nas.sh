#!/usr/bin/env bash
# The storage-failure drill of scripts/testbed.sh, which sources this file, on a
# Linux host with a NAS share mounted soft at <dir>/nora (tools/media/README.md,
# "The testbed"):
#   nas <dir>           fails unless <dir>/nora is an NFS or SMB mount point,
#                       mounted soft; writes NAS_DIR=<dir> to testbed/.env, so
#                       compose adds src/docker-compose.nas.yml; recreates the
#                       API and Worker, then runs nora's step.
#   nora's step         creates nora, her storage root /data/originals/nas/nora.
#                       Then, unless the share is unmounted or mounted hard, it
#                       copies mira's library there once (marked by
#                       .anichron-seeded), crawls it until one crawl of her storage
#                       config has read all of it (its id is then in
#                       testbed/.nora-crawled), waiting up to first_crawl_deadline,
#                       and only then likes, stars and hides her memories on
#                       strides, while she has none of them.
#   count <user>        the share's mount, the user's active and soft-deleted
#                       assets and their likes, stars and hides, then what changed
#                       since the last count, by asset id, and the latest finished
#                       crawl's outcome as the work queue shows it; keeps the count
#                       in testbed/.count-<user>.json.
#   stage-video <user>  writes a new video, the only one, into .incoming/ at the
#                       root of the user's share, where a crawl never looks.

: "${testbed:?set by scripts/testbed.sh}" "${media:?}" "${image:?}" "${nas_root:?}"
first_crawl_deadline=3600
# The work queue's largest page, and how many latest_crawl reads before it gives up.
work_page_size=200
work_pages=10
seeded=.anichron-seeded
# The ids of nora's storage configs a crawl has read the whole library of; a new database gives her a new one.
nora_crawled="$testbed/.nora-crawled"

# mount_of <path>: "<type> <options>" of the topmost mount at exactly the path; empty when none. It never
# resolves or reads the path.
mount_of() {
  findmnt -n -r -C -M "$1" -o FSTYPE,OPTIONS 2>/dev/null | tail -n 1
}

# share_problem <path>: why the path is no share the drill can use; empty when it is an NFS or SMB mount, soft,
# that answers. Only a soft mount is read.
share_problem() {
  local fstype options
  read -r fstype options < <(mount_of "$1") || true
  case "$fstype" in
    nfs | nfs4) [[ ",$options," == *,soft,* || ",$options," == *,softerr,* ]] || { echo "$1 is mounted hard: remount it soft"; return; } ;;
    cifs | smb3) [[ ",$options," != *,hard,* ]] || { echo "$1 is mounted hard: remount it soft"; return; } ;;
    "") echo "$1 is not a mount point: mount the NAS share there"; return ;;
    *) echo "$1 is a $fstype mount, not NFS or SMB"; return ;;
  esac
  ls -A "$1" >/dev/null 2>&1 || echo "$1 does not answer"
}

# need_share <path>: fails unless the path is a share the drill can use.
need_share() {
  local problem
  problem="$(share_problem "$1")"
  [ -z "$problem" ] || die "$problem"
}

# nas <dir>: the drill's host setup.
nas() {
  local dir
  existing
  need_api
  [ -d "$1" ] || die "$1 is not a folder"
  dir="$(cd "$1" && pwd -P)"
  [[ "$dir" =~ ^[A-Za-z0-9_./-]+$ ]] || die "$dir: the folder's path may hold only letters, digits, '.', '_', '-' and '/'"
  need_share "$dir/nora"
  { grep -v '^NAS_DIR=' "$testbed/.env" || true; printf 'NAS_DIR=%s\n' "$dir"; } >"$testbed/.env.new"
  chmod 600 "$testbed/.env.new"
  mv "$testbed/.env.new" "$testbed/.env"
  say "NAS_DIR=$dir"
  recreate
  setup
  nora_step
  announce
}

# marking_state <user>: the id of the user's storage config, and how many interactions they have.
marking_state() {
  local state
  state="$(sql "$1" "$(root_of "$1")" <<'SQL'
WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name')))
SELECT
  (SELECT c."Id" FROM u JOIN "StorageConfigs" c ON c."UserId" = u."Id" AND c."RootPath" = :'value'),
  (SELECT count(*) FROM u JOIN "Interactions" i ON i."UserId" = u."Id");
SQL
  )" || die "cannot reach the testbed's database"
  printf '%s\n' "$state"
}

# mark <user>: likes, stars and hides the user's memories, each on its own stride in path order, so every folder
# holds all three.
mark() {
  local marked
  marked="$(change "$1" "$1 has no memories to mark" <<'SQL'
WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name'))),
ranked AS (
  SELECT a."Id", u."Id" AS "UserId", row_number() OVER (ORDER BY a."FilePath") AS n
  FROM u
  JOIN "StorageConfigs" c ON c."UserId" = u."Id" AND NOT c."IsDisabled"
  JOIN "MediaAssets" a ON a."StorageConfigId" = c."Id"
  WHERE NOT a."IsSoftDeleted" AND NOT a."IsLivePhotoVideo"),
marked AS (
  INSERT INTO "Interactions" ("Id", "UserId", "AssetId", "IsStarred", "IsLiked", "HiddenAt", "ViewCount")
  SELECT gen_random_uuid(), "UserId", "Id", n % 5 = 1, n % 3 = 0, CASE WHEN n % 7 = 2 THEN now() END, 0
  FROM ranked WHERE n % 3 = 0 OR n % 5 = 1 OR n % 7 = 2
  ON CONFLICT ("UserId", "AssetId") DO UPDATE
    SET "IsStarred" = excluded."IsStarred", "IsLiked" = excluded."IsLiked", "HiddenAt" = excluded."HiddenAt"
  RETURNING 1)
SELECT (SELECT count(*) FROM ranked), (SELECT count(*) FROM marked);
SQL
  )"
  say "liked, starred or hid $marked of $1's memories"
}

# nora_step: nora's step, past her person; each part skipped once done, all of them while the share is unusable.
nora_step() {
  local share problem state config interactions
  share="$(nas_dir)/nora"
  problem="$(share_problem "$share")"
  if [ -n "$problem" ]; then
    say "nora's library is left as it is: $problem"
    return
  fi
  if [ ! -e "$share/$seeded" ]; then
    say "copying mira's library to nora's share"
    cp -a "$testbed/mira/." "$share/" || die "cannot copy mira's library to $share"
    : >"$share/$seeded"
  fi
  state="$(marking_state nora)"
  read -r config interactions <<<"$state"
  if ! grep -qsxF -- "$config" "$nora_crawled"; then
    crawl_of nora "$first_crawl_deadline"
    if [ -n "$crawl_skipped" ]; then
      say "nora's memories are left unmarked, as her crawl did not read her whole library ($crawl_skipped): check that $share holds it and every folder is readable, then run scripts/testbed.sh"
      return
    fi
    printf '%s\n' "$config" >>"$nora_crawled"
  fi
  [ "${interactions:-0}" -gt 0 ] || mark nora
}

# username <name>: exits with a usage error on anything but a plain username, which count keeps a file for.
username() {
  [[ "$1" =~ ^[A-Za-z0-9][A-Za-z0-9._-]*$ ]] || { echo "not a username: $1" >&2; exit 2; }
}

# share_of <user>: the host path of the user's share; fails when their root is not on the NAS.
share_of() {
  local root dir
  root="$(root_of "$1")"
  [[ "$root" == "$nas_root"/* ]] || { echo "$1's storage root $root is not on the NAS"; return 1; }
  dir="$(nas_dir)"
  [ -n "$dir" ] || { echo "no NAS share yet: run scripts/testbed.sh nas <dir>"; return 1; }
  printf '%s\n' "$dir/${root#"$nas_root"/}"
}

# latest_crawl <admin token> <user id>: the latest finished crawl of the user's configs, as the work queue lists
# it; null when none is listed.
latest_crawl() {
  local configs page after="" pages
  configs="$(api GET "/admin/storage-configs?userId=$2" "$1" | jq -c '[.[].id]')" || return 1
  for ((pages = 0; pages < work_pages; pages++)); do
    page="$(api GET "/admin/work-items?group=Finished&pageSize=$work_page_size${after:+&after=$after}" "$1")" || return 1
    jq -e --argjson c "$configs" 'any(.items[]; .kind == "Crawl" and IN(.storageConfigId; $c[]))' <<<"$page" >/dev/null \
      && { jq -c --argjson c "$configs" '[.items[] | select(.kind == "Crawl" and IN(.storageConfigId; $c[]))][0]' <<<"$page"; return; }
    after="$(jq -r '.next // empty | @uri' <<<"$page")"
    [ -n "$after" ] || break
  done
  echo null
}

# count <user>
count() {
  username "$1"
  local share fstype options found users assets file="$testbed/.count-$1.json" at admin id crawl
  if share="$(share_of "$1")"; then
    read -r fstype options < <(mount_of "$share") || true
    say "share $share: ${fstype:-not mounted}${options:+ $options}"
  fi
  found="$(sql "$1" <<'SQL'
WITH u AS (SELECT "Id" FROM "Users" WHERE "Username" = lower(trim(:'name')))
SELECT (SELECT count(*) FROM u), (
  SELECT coalesce(jsonb_agg(jsonb_build_object(
      'id', a."Id", 'path', a."FilePath", 'deleted', a."IsSoftDeleted",
      'liked', coalesce(i."IsLiked", FALSE), 'starred', coalesce(i."IsStarred", FALSE), 'hidden', i."HiddenAt" IS NOT NULL)
    ORDER BY a."FilePath"), '[]'::jsonb)
  FROM u
  JOIN "StorageConfigs" c ON c."UserId" = u."Id"
  JOIN "MediaAssets" a ON a."StorageConfigId" = c."Id"
  LEFT JOIN "Interactions" i ON i."AssetId" = a."Id" AND i."UserId" = u."Id");
SQL
  )" || die "cannot reach the testbed's database"
  read -r users assets <<<"$found"
  [ "${users:-0}" -gt 0 ] || die "no user $1"
  at="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
  printf '%s\n' "$assets" >"$file.now"
  jq -nr --arg user "$1" --slurpfile now "$file.now" --slurpfile before <(cat "$file" 2>/dev/null || echo null) '
    def marks: [if .liked then "liked" else empty end, if .starred then "starred" else empty end,
      if .hidden then "hidden" else empty end] | if length == 0 then "none" else join(" ") end;
    def line: "  \(.id) \(.path)";
    $now[0] as $now
    | ($now | map(select(.deleted | not))) as $active
    | "\($user): \($active | length) active, \($now | map(select(.deleted)) | length) soft-deleted;"
      + " \($active | map(select(.liked)) | length) liked, \($active | map(select(.starred)) | length) starred,"
      + " \($active | map(select(.hidden)) | length) hidden",
    if $before[0] == null then "no earlier count to compare with"
    else
      ($before[0].assets | map({key: .id, value: .}) | from_entries) as $was
      | ($now | map({key: .id, value: .}) | from_entries) as $is
      | [["soft-deleted", [$now[] | select(.deleted and $was[.id] != null and ($was[.id].deleted | not)) | line]],
         ["restored", [$now[] | select((.deleted | not) and $was[.id].deleted == true) | line]],
         ["moved", [$now[] | select($was[.id] != null and $was[.id].path != .path) | "  \(.id) \($was[.id].path) -> \(.path)"]],
         ["new", [$now[] | select($was[.id] == null) | line]],
         ["gone", [$before[0].assets[] | select($is[.id] == null) | line]],
         ["interactions changed", [$now[] | select($was[.id] != null and ($was[.id] | marks) != marks)
           | "\(line): \($was[.id] | marks) -> \(marks)"]]] as $changes
      | "since the count at \($before[0].at): " + ([$changes[] | "\(.[0]) \(.[1] | length)"] | join(", ")),
        ($changes[] | select(.[1] | length > 0) | "\(.[0]):", .[1][])
    end'
  jq -c --arg at "$at" '{at: $at, assets: .}' "$file.now" >"$file"
  rm -f "$file.now"
  admin="$(admin_login)" || true
  id="$([ -z "$admin" ] || user_id "$admin" "$1")" || true
  crawl="$([ -z "$id" ] || latest_crawl "$admin" "$id")" || true
  if [ -z "$crawl" ]; then
    echo "latest crawl: the work queue cannot be read"
  elif [ "$crawl" = null ]; then
    echo "latest crawl: none finished in the work queue"
  else
    jq -r '"latest crawl: \(.status) at \(.finishedAt)\(if .resultIsPartial then " (partial)" else "" end)",
      (.result // {} | "  found \(.found // 0), ingested \(.ingested // 0), failed \(.failed // 0)"),
      (.result.reconciliation // {} | "  soft-deleted \(.softDeleted // 0), restored \(.autoRestored // 0), skipped because \(.skippedBecause // "nothing")"),
      (.error // empty | "  error: \(.)")' <<<"$crawl"
  fi
}

# stage-video <user>
stage_video() {
  username "$1"
  local share
  share="$(share_of "$1")" || die "$share"
  need_share "$share"
  build_image
  docker run --rm --user "$(id -u):$(id -g)" -v "$media:/tools:ro" -v "$share:/share" "$image" \
    python /tools/testbed.py stage-video /share | sed 's/^/testbed: /'
}
