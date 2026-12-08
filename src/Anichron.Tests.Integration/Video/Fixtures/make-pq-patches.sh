#!/usr/bin/env bash
# Makes pq-patches.mov in the Worker image: 2 s of 2x2 PQ patches, BT.2020, no mastering metadata, libx265 10-bit.
# Patches, as PQ R'G'B' signal: 404040 (dark grey) | 7a6a50 (warm) / 808080 (grey, 94 cd/m²) | 906850 (bright warm).
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
image="${1:-bitbiterdev/anichron-worker:edge}"
docker run --rm --entrypoint ffmpeg -v "$here:/w" -w /w "$image" \
    -hide_banner -loglevel error \
    -f lavfi -i "color=c=0x404040:s=160x90:r=30:d=2,format=gbrp" \
    -f lavfi -i "color=c=0x7a6a50:s=160x90:r=30:d=2,format=gbrp" \
    -f lavfi -i "color=c=0x808080:s=160x90:r=30:d=2,format=gbrp" \
    -f lavfi -i "color=c=0x906850:s=160x90:r=30:d=2,format=gbrp" \
    -filter_complex "[0][1]hstack[top];[2][3]hstack[bottom];[top][bottom]vstack,scale=out_color_matrix=bt2020:out_range=tv,format=yuv420p10le" \
    -c:v libx265 -crf 4 -tag:v hvc1 \
    -x265-params "colorprim=bt2020:transfer=smpte2084:colormatrix=bt2020nc:range=limited:log-level=none" \
    -color_primaries bt2020 -color_trc smpte2084 -colorspace bt2020nc -color_range tv \
    -an -movflags +faststart -y pq-patches.mov
