#!/usr/bin/env bash
# Makes hlg-patches.mov in the Worker image: 2 s of 2x2 HLG patches, BT.2020, libx265 10-bit.
# Patches, as HLG R'G'B' signal: 5a4a3a (warm) | 404040 (grey) / bfbfbf (reference white) | ffffff (peak).
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
image="${1:-bitbiterdev/anichron-worker:edge}"
docker run --rm --entrypoint ffmpeg -v "$here:/w" -w /w "$image" \
    -hide_banner -loglevel error \
    -f lavfi -i "color=c=0x5a4a3a:s=160x90:r=30:d=2,format=gbrp" \
    -f lavfi -i "color=c=0x404040:s=160x90:r=30:d=2,format=gbrp" \
    -f lavfi -i "color=c=0xbfbfbf:s=160x90:r=30:d=2,format=gbrp" \
    -f lavfi -i "color=c=0xffffff:s=160x90:r=30:d=2,format=gbrp" \
    -filter_complex "[0][1]hstack[top];[2][3]hstack[bottom];[top][bottom]vstack,scale=out_color_matrix=bt2020:out_range=tv,format=yuv420p10le" \
    -c:v libx265 -crf 4 -tag:v hvc1 \
    -x265-params "colorprim=bt2020:transfer=arib-std-b67:colormatrix=bt2020nc:range=limited:log-level=none" \
    -color_primaries bt2020 -color_trc arib-std-b67 -colorspace bt2020nc -color_range tv \
    -an -movflags +faststart -y hlg-patches.mov
