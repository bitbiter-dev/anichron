# The media generator: Python with Pillow, pillow-heif and NumPy, plus ffmpeg
# and exiftool, at pinned versions.
#   docker build -t anichron-media tools/media
FROM python:3.15-slim-trixie@sha256:41ffdbb4535cfbbf0217721cee1e491b961b3e72f2bd53b5504317a11f3ad381

RUN apt-get update \
    && apt-get install --yes --no-install-recommends \
        ffmpeg=7:7.1.5-0+deb13u1 \
        libimage-exiftool-perl=13.25+dfsg-1 \
        fonts-dejavu-core=2.37-8 \
    && rm -rf /var/lib/apt/lists/*

RUN pip install --no-cache-dir pillow==13.0.0 pillow-heif==1.9.0 numpy==2.5.5

WORKDIR /work
