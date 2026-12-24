# The media generator: Python with Pillow, pillow-heif and NumPy, plus ffmpeg
# and exiftool, at pinned versions.
#   docker build -t anichron-media tools/media
# The stage `names` is the bare base: scripts/testbed.sh reads the cases' ids
# and the scenarios' names in it, so CI installs nothing for them.
FROM python:3.13-slim-trixie@sha256:168d3a5d10f2152f8e8d77b6843ac82c22a846cfefeef7afdf9aa630404e82a7 AS names

FROM names

RUN apt-get update \
    && apt-get install --yes --no-install-recommends \
        ffmpeg=7:7.1.5-0+deb13u1 \
        libimage-exiftool-perl=13.25+dfsg-1 \
        fonts-dejavu-core=2.37-8 \
    && rm -rf /var/lib/apt/lists/*

RUN pip install --no-cache-dir pillow==13.0.0 pillow-heif==1.9.0 numpy==2.5.5

WORKDIR /work
