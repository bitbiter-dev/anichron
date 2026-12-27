"""Draws made-up scenes and writes them as media files with the metadata a camera records (README.md)."""

import os
import shutil
import struct
import subprocess
import tempfile
from datetime import datetime
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from pillow_heif import register_heif_opener

register_heif_opener()

FONT = "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"
BITEXACT = ["-fflags", "+bitexact", "-flags:v", "+bitexact", "-flags:a", "+bitexact", "-threads", "1"]


def scene(seed: int, size: tuple[int, int]) -> Image.Image:
    rng = np.random.default_rng(seed)
    w, h = size
    y, x = np.mgrid[0:h, 0:w] / max(w, h)
    base = np.stack(
        [np.sin(x * rng.uniform(4, 9) + rng.uniform(0, 6)), np.cos(y * rng.uniform(4, 9)), np.sin((x + y) * 5)],
        axis=-1,
    )
    image = Image.fromarray(((base + 1) * 110).astype(np.uint8))
    draw = ImageDraw.Draw(image)
    for _ in range(140):
        cx, cy, r = rng.integers(0, w), rng.integers(0, h), rng.integers(12, 70)
        fill = tuple(int(c) for c in rng.integers(0, 256, 3))
        if rng.random() < 0.5:
            draw.rectangle([cx - r, cy - r // 2, cx + r, cy + r // 2], fill=fill, outline=(0, 0, 0), width=4)
        else:
            draw.ellipse([cx - r, cy - r, cx + r, cy + r], fill=fill, outline=(255, 255, 255), width=4)
    return image


def burst_frame(seed: int, frame: int, size: tuple[int, int]) -> Image.Image:
    """Frame n of a burst: one scene, cropped a few pixels further along per frame."""
    w, h = size
    shift = frame * 8
    return scene(seed, (w + 70, h + 70)).crop((shift, shift // 2, shift + w, shift // 2 + h))


def labelled(image: Image.Image, *lines: str) -> Image.Image:
    """The image with the lines written on a dark band across its middle."""
    image = image.copy()
    draw = ImageDraw.Draw(image)
    w, h = image.size
    size = max(14, min(w, h) // 12)
    font = ImageFont.truetype(FONT, size)
    band = size * len(lines) + size // 2
    top = (h - band) // 2
    draw.rectangle([0, top, w, top + band], fill=(0, 0, 0))
    for n, line in enumerate(lines):
        draw.text((w // 2, top + size // 4 + n * size), line, font=font, fill=(255, 255, 255), anchor="ma")
    return image


def arrow_up(size: tuple[int, int], *lines: str) -> Image.Image:
    """A plain card with an arrow pointing up and the lines below it, so a wrong turn or mirror shows."""
    w, h = size
    image = Image.new("RGB", size, (240, 236, 220))
    draw = ImageDraw.Draw(image)
    cx = w // 4
    draw.polygon([(cx, h // 10), (cx - h // 6, h // 3), (cx + h // 6, h // 3)], fill=(200, 30, 30))
    draw.rectangle([cx - h // 18, h // 3, cx + h // 18, h * 8 // 10], fill=(200, 30, 30))
    font = ImageFont.truetype(FONT, max(12, min(w, h) // 12))
    for n, line in enumerate(("UP", *lines)):
        draw.text((w * 2 // 5, h // 6 + n * h // 8), line, font=font, fill=(20, 20, 20))
    return image


def exif(
    taken: str | None = None,
    offset: str | None = None,
    make: str | None = None,
    model: str | None = None,
    orientation: int | None = None,
    gps: tuple[float, float] | None = None,
) -> bytes:
    data = Image.Exif()
    if make:
        data[0x010F] = make
    if model:
        data[0x0110] = model
    if orientation:
        data[0x0112] = orientation
    if taken:
        data.get_ifd(0x8769)[0x9003] = taken
    if offset:
        data.get_ifd(0x8769)[0x9011] = offset
    if gps:
        data.get_ifd(0x8825).update(_gps(*gps))
    return data.tobytes()


def _gps(latitude: float, longitude: float) -> dict:
    def dms(value: float) -> tuple:
        value = abs(value)
        degrees = int(value)
        minutes = int((value - degrees) * 60)
        return (float(degrees), float(minutes), round(((value - degrees) * 60 - minutes) * 60, 2))

    return {
        0: b"\x02\x03\x00\x00",
        1: "N" if latitude >= 0 else "S",
        2: dms(latitude),
        3: "E" if longitude >= 0 else "W",
        4: dms(longitude),
    }


def exif_clock(at: datetime) -> str:
    return at.strftime("%Y:%m:%d %H:%M:%S")


def save_image(image: Image.Image, path: Path, metadata: bytes | None = None, **options) -> None:
    """Saves in the format the path's extension names."""
    extension = path.suffix.lower()
    if metadata is not None and extension not in (".gif", ".bmp"):
        options["exif"] = metadata
    if extension in (".jpg", ".jpeg", ".webp", ".heic", ".heif", ".avif"):
        options.setdefault("quality", 85)
    if extension == ".heif":
        options["format"] = "HEIF"
    if extension == ".gif":
        image = image.convert("P", palette=Image.Palette.ADAPTIVE)
    image.save(path, **options)


def save_tiled_tiff(image: Image.Image, path: Path, taken: datetime) -> None:
    """Saves an RGB image as an uncompressed TIFF in tiles, its directory first; Pillow writes only strips."""
    tile = 256
    w, h = image.size
    tiles = [image.crop((x, y, x + tile, y + tile)).tobytes() for y in range(0, h, tile) for x in range(0, w, tile)]
    short, long, text = 3, 4, 2
    count = len(tiles)
    size = tile * tile * 3
    directory = 8
    entry_count = 13
    values = directory + 2 + entry_count * 12 + 4
    offsets, counts = values + 6, values + 6 + 4 * count
    exif_directory = counts + 4 * count
    clock = exif_directory + 2 + 12 + 4
    data = clock + 20
    entries = [
        (256, short, 1, w), (257, short, 1, h), (258, short, 3, values), (259, short, 1, 1), (262, short, 1, 2),
        (274, short, 1, 1), (277, short, 1, 3), (284, short, 1, 1), (322, short, 1, tile), (323, short, 1, tile),
        (324, long, count, offsets), (325, long, count, counts), (0x8769, long, 1, exif_directory),
    ]
    assert len(entries) == entry_count
    path.write_bytes(b"".join([
        struct.pack("<2sHI", b"II", 42, directory),
        struct.pack("<H", len(entries)), *(struct.pack("<HHII", *entry) for entry in entries), struct.pack("<I", 0),
        struct.pack("<3H", 8, 8, 8),
        struct.pack(f"<{count}I", *(data + n * size for n in range(count))),
        struct.pack(f"<{count}I", *[size] * count),
        struct.pack("<H", 1), struct.pack("<HHII", 0x9003, text, 20, clock), struct.pack("<I", 0),
        exif_clock(taken).encode() + b"\0",
        *tiles,
    ]))


def ffmpeg(*args: str) -> None:
    subprocess.run(["ffmpeg", "-hide_banner", "-loglevel", "error", "-y", *args], check=True)


def exiftool(path: Path, *tags: str) -> None:
    subprocess.run(["exiftool", "-q", "-overwrite_original", *tags, str(path)], check=True)


def video(
    path: Path,
    seconds: float,
    size: tuple[int, int] = (480, 360),
    rate: int = 15,
    sound: bool = False,
    label: Image.Image | None = None,
    apple_date: str | None = None,
    raw_apple_date: str | None = None,
    created: str | None = None,
    location: tuple[float, float] | None = None,
    rotation: int | None = None,
    source: str = "testsrc2",
) -> None:
    """A test pattern with an optional label laid over it.

    apple_date is com.apple.quicktime.creationdate as exiftool writes it (2023:04:11 00:20:00+09:00), created the movie
    header's UTC time and location com.apple.quicktime.location.ISO6709; all three where an iPhone puts them. A rotation
    is stored as the track's display matrix. raw_apple_date is the same key written as given, where exiftool would add
    an offset.
    """
    w, h = size
    with tempfile.TemporaryDirectory() as work:
        spec = f"{source}{':' if '=' in source else '='}size={w}x{h}:rate={rate}:duration={seconds}"
        inputs = ["-f", "lavfi", "-i", spec]
        filters = []
        if label is not None:
            overlay = Path(work) / "label.png"
            label.save(overlay)
            inputs += ["-i", str(overlay)]
            filters = ["-filter_complex", "[0:v][1:v]overlay=(W-w)/2:(H-h)/2"]
        if sound:
            inputs += ["-f", "lavfi", "-i", f"sine=frequency=440:duration={seconds}"]
        audio = ["-c:a", "aac", "-b:a", "64k", "-shortest"] if sound else ["-an"]
        metadata = ["-map_metadata", "-1"]
        if created:
            metadata += ["-metadata", f"creation_time={created}"]
        if raw_apple_date:
            metadata += ["-metadata", f"com.apple.quicktime.creationdate={raw_apple_date}", "-movflags", "use_metadata_tags"]
        encoded = Path(work) / f"encoded{path.suffix}"
        ffmpeg(
            *inputs, *filters,
            "-c:v", "libx264", "-preset", "veryfast", "-crf", "30", "-pix_fmt", "yuv420p",
            *audio, *metadata, *BITEXACT, str(encoded),
        )
        if rotation is None:
            shutil.move(encoded, path)
        else:
            ffmpeg("-display_rotation", str(rotation), "-i", str(encoded), "-c", "copy", "-map_metadata", "0",
                   *BITEXACT, str(path))
    keys = [f"-Keys:CreationDate={apple_date}"] if apple_date else []
    if location:
        keys.append(f"-Keys:GPSCoordinates={location[0]}, {location[1]}")
    if keys:
        exiftool(path, *keys)


def avi(path: Path, seconds: float, taken: datetime | None, size: tuple[int, int] = (480, 360),
        label: Image.Image | None = None) -> None:
    """An MJPEG AVI; taken is written as the IDIT chunk cameras record, in the room ffmpeg's header padding leaves."""
    w, h = size
    with tempfile.TemporaryDirectory() as work:
        inputs = ["-f", "lavfi", "-i", f"testsrc2=size={w}x{h}:rate=15:duration={seconds}"]
        filters = []
        if label is not None:
            overlay = Path(work) / "label.png"
            label.save(overlay)
            inputs += ["-i", str(overlay)]
            filters = ["-filter_complex", "[0:v][1:v]overlay=(W-w)/2:(H-h)/2"]
        ffmpeg(*inputs, *filters, "-c:v", "mjpeg", "-q:v", "6", "-an", "-map_metadata", "-1", *BITEXACT, str(path))
    if taken is not None:
        value = f"{taken:%a %b} {taken.day} {taken:%H:%M:%S %Y}\n".encode()
        _write_idit(path, value + b"\0" * (2 - len(value) % 2))


def _write_idit(path: Path, value: bytes) -> None:
    data = bytearray(path.read_bytes())
    hdrl_size = struct.unpack_from("<I", data, 16)[0]
    if data[12:16] != b"LIST" or data[20:24] != b"hdrl":
        raise ValueError(f"{path}: no hdrl list first")
    offset, end = 24, 20 + hdrl_size
    while offset < end:
        chunk, size = data[offset:offset + 4], struct.unpack_from("<I", data, offset + 4)[0]
        if chunk == b"JUNK" and size >= len(value) + 8:
            rest = size - len(value) - 8
            data[offset:offset + 8 + size] = (
                b"IDIT" + struct.pack("<I", len(value)) + value + b"JUNK" + struct.pack("<I", rest) + bytes(rest)
            )
            path.write_bytes(bytes(data))
            return
        offset += 8 + size + (size & 1)
    raise ValueError(f"{path}: no padding in hdrl for IDIT")
