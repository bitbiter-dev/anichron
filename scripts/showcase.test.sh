#!/usr/bin/env bash
# Tests for tools/media/showcase.py, the README screenshots' library. Run: scripts/showcase.test.sh
#
# Runs the generator image (tools/media/Dockerfile), so it needs Docker.
set -uo pipefail

here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
media="$here/../tools/media"
image="anichron-media"
failures=0
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

pass() { printf '  ok   %s\n' "$1"; }
fail() { printf '  FAIL %s\n     expected: %s\n     actual:   %s\n' "$1" "$2" "$3"; failures=$((failures + 1)); }

assert_eq() {
  if [ "$2" = "$3" ]; then pass "$1"; else fail "$1" "$2" "$3"; fi
}

docker build --quiet --tag "$image" "$media" >/dev/null || { echo 'could not build the generator image' >&2; exit 1; }

in_image() {
  docker run --rm --user "$(id -u):$(id -g)" -v "$media:/tools:ro" -v "$work:/work" "$image" "$@"
}

# A source folder of six photos, each with a date, a position and a camera already in it.
mkdir -p "$work/source"
in_image python -c '
import sys; sys.path.insert(0, "/tools")
from pathlib import Path
from PIL import Image
from drawing import exif, save_image
for n in range(1, 7):
    save_image(Image.new("RGB", (64, 48), (n * 40, 90, 60)), Path(f"/work/source/{n:02}-meadow.jpg"),
               exif(taken="2001:02:03 04:05:06", make="Camera", gps=(47.37, 8.54)))
' || { echo 'could not write the source photos' >&2; exit 1; }
printf '# Credits\n' > "$work/source/README.md"
before=$(cd "$work/source" && shasum -a 256 ./*)

# dates <library>: each photo's name and date taken, one per line.
dates() {
  in_image exiftool -q -s3 -n -p '$FileName $DateTimeOriginal' "/work/$1" | sort
}
# others <library> <photo>: its position, camera and every other date it holds.
others() {
  in_image exiftool -q -s -G0 -GPS:all -Make -Model -XMP:all -IPTC:all -AllDates --DateTimeOriginal "/work/$1/$2"
}

echo "re-dating"

in_image python /tools/showcase.py /work/source /work/library 2026-12-14
assert_eq "it succeeds" '0' "$?"
assert_eq "each photo is one to five years back, a minute apart from noon; the last four 1-4 days before the shot day" \
'01-meadow.jpg 2025:12:14 12:00:00
02-meadow.jpg 2024:12:14 12:01:00
03-meadow.jpg 2023:12:13 12:02:00
04-meadow.jpg 2022:12:12 12:03:00
05-meadow.jpg 2021:12:11 12:04:00
06-meadow.jpg 2025:12:10 12:05:00' "$(dates library)"
assert_eq "and keeps no other metadata, no position or camera" '' "$(others library 01-meadow.jpg)"
assert_eq "only the photos are copied" '' "$(find "$work/library" -type f ! -name '*.jpg')"
assert_eq "the source is left as it was" "$before" "$(cd "$work/source" && shasum -a 256 ./*)"

echo "leap day"

in_image python /tools/showcase.py /work/source /work/leap 2028-02-29
assert_eq "a leap day falls back to 28 February in other years" \
'01-meadow.jpg 2027:02:28 12:00:00
02-meadow.jpg 2026:02:28 12:01:00
03-meadow.jpg 2025:02:28 12:02:00
04-meadow.jpg 2024:02:27 12:03:00
05-meadow.jpg 2023:02:26 12:04:00
06-meadow.jpg 2027:02:25 12:05:00' "$(dates leap)"

echo "new year"

in_image python /tools/showcase.py /work/source /work/january 2026-01-02
assert_eq "a recent day before 1 January falls in the year before" \
'01-meadow.jpg 2025:01:02 12:00:00
02-meadow.jpg 2024:01:02 12:01:00
03-meadow.jpg 2023:01:01 12:02:00
04-meadow.jpg 2021:12:31 12:03:00
05-meadow.jpg 2020:12:30 12:04:00
06-meadow.jpg 2024:12:29 12:05:00' "$(dates january)"

echo "usage"

in_image python /tools/showcase.py /work/source /work/bad 14.12.2026 >/dev/null 2>&1
assert_eq "a shot day that is not YYYY-MM-DD fails" '2' "$?"

if [ "$failures" -gt 0 ]; then
  printf '\n%d failure(s)\n' "$failures"
  exit 1
fi
printf '\nall passed\n'
