#!/usr/bin/env bash
# Makes p3-patches.mov in the Worker image: 2 s of 2x2 Display P3 patches, as a Live Photo's video tags them
# (smpte432 primaries, bt709 transfer, smpte170m matrix), libx265 8-bit.
# Patches, as P3 R'G'B' signal: b04030 (red) | a0a040 (olive) / c06040 (orange) | 808080 (grey).
set -euo pipefail
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
image="${1:-bitbiterdev/anichron-worker:edge}"
docker run --rm --entrypoint ffmpeg -v "$here:/w" -w /w "$image" \
    -hide_banner -loglevel error \
    -f lavfi -i "color=c=0xb04030:s=160x90:r=30:d=2,format=gbrp" \
    -f lavfi -i "color=c=0xa0a040:s=160x90:r=30:d=2,format=gbrp" \
    -f lavfi -i "color=c=0xc06040:s=160x90:r=30:d=2,format=gbrp" \
    -f lavfi -i "color=c=0x808080:s=160x90:r=30:d=2,format=gbrp" \
    -filter_complex "[0][1]hstack[top];[2][3]hstack[bottom];[top][bottom]vstack,scale=out_color_matrix=bt601:out_range=tv,format=yuv420p" \
    -c:v libx265 -crf 4 -tag:v hvc1 \
    -x265-params "colorprim=smpte432:transfer=bt709:colormatrix=smpte170m:range=limited:log-level=none" \
    -color_primaries smpte432 -color_trc bt709 -colorspace smpte170m -color_range tv \
    -an -movflags +faststart -y p3-patches.mov
