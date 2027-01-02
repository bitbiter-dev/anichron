"""Writes the testbed library and its checklist from one case table, and runs its scenarios (README.md).

    python testbed.py generate [--scenarios]   the library, in place; or only the scenarios' files, without a checklist
    python testbed.py checklist    CHECKLIST.md only
    python testbed.py cases        the cases' ids, as JSON
    python testbed.py scenarios    the scenarios' names, as JSON
    python testbed.py prepare [<name>]   puts a scenario, or every one that has run, back to its subjects; prints as
                                         JSON whether that changed anything, and the paths its Before state hides and stars
    python testbed.py scenario <name>
    python testbed.py runs         each scenario's name, its date this year and how many crawls it takes, as JSON
    python testbed.py judge <name> prints how the snapshots .check/{first,before,now}.json differ from what the
                                   scenario declares, a line each
    python testbed.py stage-video <share>   a new video, the only file in <share>/.incoming/

`cases`, `scenarios`, `runs` and `judge` run on a bare Python.
"""

import argparse
import hashlib
import inspect
import json
import os
import random
import shutil
import subprocess
import sys
import zlib
from dataclasses import dataclass, field
from datetime import date, datetime, time, timedelta, timezone
from functools import cache, partial
from multiprocessing import Pool
from pathlib import Path
from typing import Callable
from zoneinfo import ZoneInfo

from expectations import (HIDDEN, NEW, NOWHERE, Asset, Counts, Expectation, KnownFailure, described, judge,
                          removed)

ROOT = Path(os.environ.get("TESTBED_ROOT", "/testbed"))
SAMPLES = Path(__file__).parent / "samples"
STASH = "stash"
MARKS = ".scenarios"
SNAPSHOTS = ".check"
RECIPES = ".recipes.json"
LIBRARIES = ("mira", "alice")
STAGED = ".incoming"
STAGED_SECONDS = 120
STAGED_SIZE = (1920, 1080)

FEATURE = (1200, 900)
BACKGROUND = (640, 480)
STANDARD = [((4, 3), 70), ((3, 4), 50), ((3, 2), 10), ((2, 3), 10), ((16, 9), 15), ((9, 16), 15), ((1, 1), 10)]
ODD = [((4, 1), "panorama"), ((8, 1), "panorama"), ((21, 9), "ultra-wide"), ((1, 6), "scrollshot"),
       ((1, 10), "scrollshot")]
ODD_DAY = 15
CAMERA = ("Anichron", "Testbed Camera")
FIRST, LAST = date(2021, 1, 1), date(2025, 12, 31)

TOKYO = (35.6895, 139.6917)
HONOLULU = (21.3069, -157.8583)


@dataclass(frozen=True)
class File:
    path: str
    make: Callable[[Path], None] | None = None
    link: str | None = None


@dataclass
class Case:
    id: str
    title: str
    files: list[File]
    see: list[str]
    days: list[date] = field(default_factory=list)
    owns: list[date] = field(default_factory=list)
    reserve: list[date] = field(default_factory=list)
    where: list[str] = field(default_factory=list)
    samples: list[str] = field(default_factory=list)
    scenario: str | None = None
    group: str | None = None

    def covered(self) -> bool:
        return all((SAMPLES / name).exists() for name in self.samples)


# --- makers: each writes one file at the path it is given ---------------------------------------------------------


def _still(target: Path, seed: int, taken: datetime | None, lines: tuple[str, ...], size=FEATURE, offset=None,
           camera=CAMERA, orientation=None, gps=None) -> None:
    from drawing import exif, exif_clock, labelled, save_image, scene
    image = labelled(scene(seed, size), *lines)
    make, model = camera or (None, None)
    save_image(image, target, exif(exif_clock(taken) if taken else None, offset, make, model, orientation, gps))


def _tiled_tiff(target: Path, seed: int, taken: datetime, lines: tuple[str, ...]) -> None:
    from drawing import labelled, save_tiled_tiff, scene
    save_tiled_tiff(labelled(scene(seed, FEATURE), *lines), target, taken)


def _tagged(target: Path, seed: int, lines: tuple[str, ...], tags: tuple[str, ...], camera=CAMERA) -> None:
    from drawing import exiftool
    _still(target, seed, None, lines, camera=camera)
    exiftool(target, *tags)


def _frame(target: Path, seed: int, frame: int, taken: datetime | None, lines: tuple[str, ...], size=FEATURE,
           camera=CAMERA, tags: tuple[str, ...] = ()) -> None:
    from drawing import burst_frame, exif, exif_clock, exiftool, labelled, save_image
    image = labelled(burst_frame(seed, frame, size), *lines)
    make, model = camera or (None, None)
    save_image(image, target, exif(exif_clock(taken) if taken else None, None, make, model))
    if tags:
        exiftool(target, *tags)


def _inverse(orientation: int):
    """The transpose whose undoing an EXIF orientation asks for; None for upright."""
    from PIL.Image import Transpose
    return {
        1: None,
        2: Transpose.FLIP_LEFT_RIGHT,
        3: Transpose.ROTATE_180,
        4: Transpose.FLIP_TOP_BOTTOM,
        5: Transpose.TRANSPOSE,
        6: Transpose.ROTATE_90,
        7: Transpose.TRANSVERSE,
        8: Transpose.ROTATE_270,
    }[orientation]


def _oriented(target: Path, orientation: int, taken: datetime, lines: tuple[str, ...], exif_after: int | None = None,
              size=(1200, 800)):
    from drawing import arrow_up, exif, exif_clock, exiftool, save_image
    upright = arrow_up(size, *lines)
    method = _inverse(orientation)
    stored = upright.transpose(method) if method is not None else upright
    save_image(stored, target, exif(exif_clock(taken), None, *CAMERA, orientation))
    if exif_after is not None:
        exiftool(target, f"-IFD0:Orientation#={exif_after}")


def _video(target: Path, seconds: float, lines: tuple[str, ...], size=(480, 360), **options) -> None:
    from PIL import Image

    from drawing import labelled, video
    label = labelled(Image.new("RGB", (size[0] * 3 // 4, size[1] // 2), (40, 40, 40)), *lines) if lines else None
    video(target, seconds, size=size, label=label, **options)


def _rotated_video(target: Path, apple_date: str, lines: tuple[str, ...]) -> None:
    from PIL import Image

    from drawing import arrow_up, video
    card = arrow_up((360, 480), *lines).transpose(Image.Transpose.ROTATE_270)
    video(target, 3, size=card.size, label=card, apple_date=apple_date, rotation=90, source="color=c=black")


def _avi(target: Path, taken: datetime, lines: tuple[str, ...]) -> None:
    from PIL import Image

    from drawing import avi, labelled
    avi(target, 2, taken, label=labelled(Image.new("RGB", (360, 180), (40, 40, 40)), *lines))


def _text(target: Path, content: str) -> None:
    target.write_text(content)


def _cut(target: Path, make: Callable[[Path], None], keep: float) -> None:
    make(target)
    data = target.read_bytes()
    target.write_bytes(data[: int(len(data) * keep)])


def _oversized(target: Path, make: Callable[[Path], None], side: int) -> None:
    make(target)
    data = bytearray(target.read_bytes())
    data[16:24] = side.to_bytes(4, "big") * 2
    data[29:33] = zlib.crc32(data[12:29]).to_bytes(4, "big")
    target.write_bytes(data)


def _noise(target: Path, seed: int, size: int) -> None:
    target.write_bytes(random.Random(seed).randbytes(size))


def _sample(target: Path, name: str, day: date) -> None:
    from drawing import exiftool
    shutil.copyfile(SAMPLES / name, target)
    taken = subprocess.run(
        ["exiftool", "-s3", "-d", "%Y-%m-%d", "-DateTimeOriginal", "-CreationDate", str(target)],
        check=True, capture_output=True, text=True,
    ).stdout.split()
    if taken:
        shift = (day - date.fromisoformat(taken[0])).days
        sign = "+" if shift >= 0 else "-"
        exiftool(target, f"-AllDates{sign}={abs(shift)} 0:0:0", f"-Keys:CreationDate{sign}={abs(shift)} 0:0:0")


# --- the table ---------------------------------------------------------------------------------------------------


def size_by_long_edge(ratio: tuple[int, int], edge: int) -> tuple[int, int]:
    w, h = ratio
    return (edge, round(edge * h / w)) if w >= h else (round(edge * w / h), edge)


def size_by_short_edge(ratio: tuple[int, int], edge: int) -> tuple[int, int]:
    w, h = ratio
    return (round(edge * w / h), edge) if w >= h else (edge, round(edge * h / w))


def shape(ratio: tuple[int, int], size: tuple[int, int], kind: str | None = None) -> tuple[str, str]:
    """A label's two lines: the ratio, with its kind if it has one, and the pixel size."""
    name = f"{ratio[0]}:{ratio[1]}"
    return f"{name} {kind}" if kind else name, f"{size[0]}x{size[1]}"


def at(day: date, clock: str) -> datetime:
    return datetime.combine(day, time.fromisoformat(clock))


def apple(moment: datetime, offset: str = "+01:00") -> str:
    return f"{moment:%Y:%m:%d %H:%M:%S}{offset}"


def still(path: str, seed: int, taken: datetime | None, *lines: str, **options) -> File:
    return File(path, partial(_still, seed=seed, taken=taken, lines=lines, **options))


def clip(path: str, seconds: float, *lines: str, **options) -> File:
    return File(path, partial(_video, seconds=seconds, lines=lines, **options))


def cases(zone: ZoneInfo) -> list[Case]:
    """Every case; only text may depend on the zone, so the library is the same in every zone."""
    table: list[Case] = []

    def add(case: Case) -> None:
        table.append(case)

    # Formats ----------------------------------------------------------------------------------------------------
    d = date(2024, 3, 2)
    photos = []
    for n, ext in enumerate(["jpg", "jpeg", "png", "heic", "heif", "avif", "webp", "tiff"]):
        photos.append(still(f"mira/features/photo-formats/format.{ext}", 100 + n, at(d, f"10:{n * 5:02}:00"),
                            "photo-formats", f".{ext}"))
    photos.append(File("mira/features/photo-formats/format.gif", partial(
        _tagged, seed=110, lines=("photo-formats", ".gif"), camera=None,
        tags=(f"-XMP-photoshop:DateCreated={d}T10:40:00",))))
    add(Case("photo-formats", "Every photo format", photos, days=[d], see=[
        "9 photos, one each of .jpg, .jpeg, .png, .heic, .heif, .avif, .webp, .tiff and .gif, each labelled with its format.",
        "Every one opens, full size and sharp. A BMP records no date, so the .bmp shows on the Removed page after the"
        " `delete` scenario.",
    ]))

    d = date(2024, 3, 4)
    add(Case("video-formats", "Every video format", [
        clip("mira/features/video-formats/format.mov", 3, "video-formats", ".mov",
             apple_date=apple(at(d, "11:00:00"))),
        clip("mira/features/video-formats/format.mp4", 3, "video-formats", ".mp4",
             apple_date=apple(at(d, "11:05:00"))),
        clip("mira/features/video-formats/format.m4v", 3, "video-formats", ".m4v",
             apple_date=apple(at(d, "11:10:00"))),
        File("mira/features/video-formats/format.avi",
             partial(_avi, taken=at(d, "11:15:00"), lines=("video-formats", ".avi"))),
    ], days=[d], see=["4 videos, .mov, .mp4, .m4v and .avi, each labelled. Every one plays, with a poster first."]))

    # Skipped and rejected files -------------------------------------------------------------------------------------
    d = date(2024, 3, 6)
    s = "mira/features/skipped"
    add(Case("skipped", "Skipped files", [
        still(f"{s}/kept.jpg", 120, at(d, "09:00:00"), "skipped", "the only memory here"),
        still(f"{s}/.dot-file.jpg", 121, at(d, "09:10:00"), "skipped", "WRONG: a dot-file"),
        still(f"{s}/.dot-folder/inside.jpg", 122, at(d, "09:20:00"), "skipped", "WRONG: a dot-folder"),
        still(f"{s}/@eaDir/inside.jpg", 123, at(d, "09:30:00"), "skipped", "WRONG: a NAS folder"),
        still(f"{s}/Old.photoslibrary/inside.jpg", 124, at(d, "09:40:00"), "skipped", "WRONG: an app library"),
        File(f"{s}/notes.txt", partial(_text, content="Not media.\n")),
        File(f"{s}/IMG_0001.AAE", partial(_text, content="<?xml version=\"1.0\"?><plist/>\n")),
        File(f"{s}/clip.mkv", partial(_noise, seed=125, size=2_000)),
        File(f"{s}/clip.wmv", partial(_noise, seed=126, size=2_000)),
        File(f"{s}/link.jpg", link="kept.jpg"),
        File(f"{s}/linked-folder", link="../photo-formats"),
    ], days=[d], see=[
        "One memory, \"the only memory here\". Nothing labelled WRONG, and no photo format shown twice.",
        "Work items, mira's crawl: `skippedUnsupported` 4 (.txt, .AAE, .mkv, .wmv) and `skippedLinks` 2.",
    ]))

    d = date(2024, 3, 8)
    s = "mira/features/broken"
    add(Case("broken", "Rejected files", [
        still(f"{s}/intact.jpg", 130, at(d, "08:00:00"), "broken", "the only memory here"),
        File(f"{s}/cut.jpg", partial(_cut, make=partial(_still, seed=131, taken=at(d, "08:10:00"),
                                                         lines=("broken", "WRONG: cut JPEG")), keep=0.6)),
        File(f"{s}/cut.heic", partial(_cut, make=partial(_still, seed=132, taken=at(d, "08:20:00"),
                                                          lines=("broken", "WRONG: cut HEIC")), keep=0.6)),
        File(f"{s}/cut.webp", partial(_cut, make=partial(_still, seed=133, taken=at(d, "08:30:00"),
                                                          lines=("broken", "WRONG: cut WebP")), keep=0.6)),
        File(f"{s}/cut.tiff", partial(_cut, make=partial(_tiled_tiff, seed=136, taken=at(d, "08:50:00"),
                                                          lines=("broken", "WRONG: cut tiled TIFF")), keep=0.6)),
        File(f"{s}/corrupt.jpg", partial(_noise, seed=134, size=40_000)),
        File(f"{s}/oversized.png", partial(_oversized, make=partial(_still, seed=135, taken=at(d, "08:40:00"),
                                                                    lines=("broken", "WRONG: 2,500 megapixels")),
                                           side=50_000)),
    ], days=[d], see=[
        "One memory, \"the only memory here\": no half-blank or partly black memory.",
        "Work items, mira's first crawl: `failed` 6. Later crawls count them in `skippedFailing` until they're due"
        " again, then in `failed`.",
    ]))

    # Capture dates ----------------------------------------------------------------------------------------------
    d = date(2023, 4, 3)
    add(Case("exif-offset", "EXIF date with an offset", [
        still("mira/features/exif-offset/a.jpg", 140, at(d, "00:30:00"), "exif-offset", "00:30 +09:00",
              offset="+09:00"),
    ], days=[d], reserve=[d - timedelta(days=1)], see=[
        "One photo, taken at 00:30 on this day. (In UTC it is the day before: a memory there means the offset moved"
        " it.)",
    ]))

    d = date(2023, 4, 5)
    add(Case("exif-no-offset", "EXIF date without an offset", [
        still("mira/features/exif-no-offset/a.jpg", 141, at(d, "23:45:00"), "exif-no-offset", "23:45"),
    ], days=[d], reserve=[d + timedelta(days=1)], see=["One photo, taken at 23:45 on this day, whatever `TZ` is."]))

    d = date(2023, 4, 7)
    add(Case("xmp", "XMP date", [
        File("mira/features/xmp/a.jpg", partial(_tagged, seed=142, lines=("xmp", "21:10 +02:00"),
                                                 tags=(f"-XMP-photoshop:DateCreated={d}T21:10:00+02:00",))),
    ], days=[d], see=["One photo, taken at 21:10, from XMP `photoshop:DateCreated` alone."]))

    d = date(2023, 4, 9)
    add(Case("iptc", "IPTC date", [
        File("mira/features/iptc/a.jpg", partial(_tagged, seed=143, lines=("iptc", "08:15 +01:00"), tags=(
            f"-IPTC:DateCreated={d:%Y:%m:%d}", "-IPTC:TimeCreated=08:15:00+01:00"))),
    ], days=[d], see=["One photo, taken at 08:15, from IPTC `DateCreated` and `TimeCreated` alone."]))

    d = date(2023, 4, 11)
    add(Case("apple-date", "Apple creation date", [
        clip("mira/features/apple-date/a.mov", 3, "apple-date", "00:20 +09:00",
             apple_date=apple(at(d, "00:20:00"), "+09:00"), created=f"{d - timedelta(days=1)}T15:20:00Z"),
    ], days=[d], reserve=[d - timedelta(days=1)], see=[
        "One video, taken at 00:20 on this day: Apple's creation date wins over the movie header's UTC time,"
        " which is the day before.",
    ]))

    moment = datetime(2023, 4, 12, 12, 0, tzinfo=timezone.utc)
    local = moment.astimezone(zone)
    add(Case("apple-date-no-offset", "Apple creation date without an offset", [
        clip("mira/features/apple-date-no-offset/a.mov", 3, "apple-date-no-offset", "21:45, no offset",
             raw_apple_date="2023-04-12T21:45:00", created="2023-04-12T12:00:00Z"),
    ], days=[local.date()], owns=[date(2023, 4, 12), date(2023, 4, 13)], see=[
        f"One video at {local:%H:%M}: its movie header's 12:00 UTC, read in `TZ` ({zone.key}). Its Apple creation date,"
        " 21:45 with no offset, is not trusted.",
    ]))

    d = date(2023, 4, 18)
    add(Case("avi-date", "AVI date", [
        File("mira/features/avi-date/a.avi", partial(_avi, taken=at(d, "19:00:00"), lines=("avi-date", "19:00"))),
    ], days=[d], see=["One video, taken at 19:00, from the AVI's `IDIT` chunk."]))

    moment = datetime(2023, 4, 15, 23, 30, tzinfo=timezone.utc)
    local = moment.astimezone(zone)
    add(Case("utc-date", "A moment recorded only in UTC", [
        clip("mira/features/utc-date/a.mp4", 3, "utc-date", "23:30 UTC", created="2023-04-15T23:30:00Z"),
    ], days=[local.date()], owns=[date(2023, 4, 15), date(2023, 4, 16)], reserve=[date(2023, 4, 14)], see=[
        f"One video at {local:%H:%M}: its movie header's 23:30 UTC on 15 April, read in `TZ` ({zone.key}).",
    ]))

    # Capture zones --------------------------------------------------------------------------------------------------
    moment = datetime(2023, 5, 2, 20, 0, tzinfo=timezone.utc)
    there = moment.astimezone(ZoneInfo("Asia/Tokyo"))
    here = moment.astimezone(zone)
    add(Case("zone-tokyo", "A capture zone east of UTC", [
        clip("mira/features/zone-tokyo/a.mp4", 3, "zone-tokyo", "video, 20:00 UTC",
             created="2023-05-02T20:00:00Z", location=TOKYO),
        still("mira/features/zone-tokyo/b.jpg", 150, at(there.date(), "07:00:00"), "zone-tokyo", "photo, 07:00",
              gps=TOKYO),
    ], days=[there.date()], reserve=[date(2023, 5, 2), date(2023, 5, 3)], see=[
        f"A video at {there:%H:%M}: 20:00 UTC read in Tokyo, where its GPS is. In `TZ` it would be"
        f" {here:%-d %B %H:%M}.",
        "A photo at 07:00 with GPS in Tokyo: a photo's recorded time is never moved by its zone.",
    ]))

    moment = datetime(2023, 5, 7, 6, 0, tzinfo=timezone.utc)
    there = moment.astimezone(ZoneInfo("Pacific/Honolulu"))
    here = moment.astimezone(zone)
    add(Case("zone-honolulu", "A capture zone west of UTC", [
        clip("mira/features/zone-honolulu/a.mp4", 3, "zone-honolulu", "video, 06:00 UTC",
             created="2023-05-07T06:00:00Z", location=HONOLULU),
    ], days=[there.date()], reserve=[date(2023, 5, 6), date(2023, 5, 7)], see=[
        f"A video at {there:%H:%M}: 06:00 UTC on 7 May read in Honolulu. In `TZ` it would be {here:%-d %B %H:%M}.",
    ]))

    s = "mira/features/undated"
    add(Case("undated", "Undated files", [
        still(f"{s}/no-date.jpg", 160, None, "undated", ".jpg"),
        still(f"{s}/no-date.png", 161, None, "undated", ".png", camera=None),
        still(f"{s}/format.bmp", 162, None, "undated", ".bmp", camera=None),
        clip(f"{s}/no-date.mp4", 2, "undated", ".mp4"),
    ], where=["/undated"], see=[
        "On no day: 3 photos and a video that record no date (.jpg, .png, .bmp, .mp4). Undated lists them,"
        " newest modified first, each captioned Modified with its file's date. The `delete` scenario"
        " shows an undated file on the Removed page.",
    ]))

    d = date(2023, 6, 2)
    s = "mira/features/date-only"
    add(Case("date-only", "A date without a time", [
        *(File(f"{s}/frame {n}.jpg", partial(_frame, seed=170, frame=n, taken=None,
                                             lines=("date-only", f"frame {n}"),
                                             tags=(f"-XMP-photoshop:DateCreated={d}",))) for n in (1, 2, 3)),
        File(f"{s}/iptc.jpg", partial(_tagged, seed=171, lines=("date-only", "IPTC"),
                                      tags=(f"-IPTC:DateCreated={d:%Y:%m:%d}",))),
    ], days=[d], see=[
        "4 photos with a date and no time: 3 near-identical frames from one camera (XMP) and one from IPTC.",
        "No burst: a date without a time is never a burst candidate.",
    ]))

    # Live Photos ----------------------------------------------------------------------------------------------------
    d = date(2022, 7, 2)
    t = at(d, "12:00:00")
    add(Case("live-photo", "A Live Photo", [
        still("mira/features/live-photo/IMG_0100.HEIC", 180, t, "live-photo", "hold for Live"),
        clip("mira/features/live-photo/IMG_0100.MOV", 2, "live-photo", "the video", apple_date=apple(t)),
        still("mira/features/live-photo/IMG_0203.heif", 185, at(d, "12:05:00"), "live-photo", ".heif, hold for Live"),
        clip("mira/features/live-photo/IMG_0203.mov", 2, "live-photo", "the .heif's video",
             apple_date=apple(at(d, "12:05:00"))),
    ], days=[d], see=["2 Live Photo memories, a .HEIC and a .heif. Holding Live plays each one's video, then the photo"
                      " comes back."]))

    d = date(2022, 7, 4)
    s = "mira/features/live-near-misses"
    pairs = [("IMG_0201.jpg", "IMG_0201.mov"), ("IMG_0202.heic", "IMG_0202.mp4"), ("IMG_0203.avif", "IMG_0203.mov"),
             ("a/IMG_0204.heic", "b/IMG_0204.mov")]
    files = []
    for n, (photo, mov) in enumerate(pairs):
        t = at(d, f"1{n}:00:00")
        files.append(still(f"{s}/{photo}", 190 + n, t, "live-near-misses", photo))
        files.append(clip(f"{s}/{mov}", 2, "live-near-misses", mov, apple_date=apple(t)))
    add(Case("live-near-misses", "Live Photo near-misses", files, days=[d], see=[
        "8 memories, 4 photos and 4 videos, none of them Live: .jpg+.mov, .heic+.mp4, .avif+.mov, and a .heic"
        " and .mov of one name in two folders.",
    ]))

    # Bursts ---------------------------------------------------------------------------------------------------------
    def frames(case: str, d: date, seed: int, seconds: list[int], cameras=None, start="14:00:00") -> list[File]:
        t = at(d, start)
        return [File(f"mira/features/{case}/frame {n + 1}.jpg", partial(
            _frame, seed=seed, frame=n, taken=t + timedelta(seconds=s), lines=(case, f"frame {n + 1}"),
            camera=(cameras[n] if cameras else CAMERA))) for n, s in enumerate(seconds)]

    d = date(2022, 8, 2)
    add(Case("burst", "A burst", frames("burst", d, 200, [0, 1, 2, 3, 4]), days=[d], see=[
        "One burst memory, frame 1 its cover. Opening it shows frames 1-5.",
    ]))
    d = date(2022, 8, 4)
    add(Case("burst-beyond-gap", "Burst near-miss: beyond the gap", frames("burst-beyond-gap", d, 201, [0, 180]),
             days=[d], see=["2 separate photos: the same scene 3 minutes apart, past the 2-minute gap."]))
    d = date(2022, 8, 6)
    add(Case("burst-other-camera", "Burst near-miss: another camera",
             frames("burst-other-camera", d, 202, [0, 1], cameras=[CAMERA, ("Anichron", "Other Camera")]),
             days=[d], see=["2 separate photos: the same scene a second apart, from two cameras."]))
    d = date(2022, 8, 8)
    add(Case("burst-no-camera", "Burst near-miss: no Make or Model",
             frames("burst-no-camera", d, 203, [0, 1], cameras=[None, None]),
             days=[d], see=["2 separate photos: the same scene a second apart, with no camera recorded."]))
    d = date(2022, 8, 10)
    t = at(d, "14:00:00")
    add(Case("burst-dissimilar", "Burst near-miss: a dissimilar scene in the gap", [
        File("mira/features/burst-dissimilar/frame 1.jpg", partial(
            _frame, seed=204, frame=0, taken=t, lines=("burst-dissimilar", "scene A, frame 1"))),
        still("mira/features/burst-dissimilar/other.jpg", 205, t + timedelta(seconds=20),
              "burst-dissimilar", "scene B"),
        File("mira/features/burst-dissimilar/frame 2.jpg", partial(
            _frame, seed=204, frame=1, taken=t + timedelta(seconds=40), lines=("burst-dissimilar", "scene A, frame 2"))),
    ], days=[d], see=["A burst of scene A's 2 frames, and scene B as its own photo between them."]))
    d = date(2022, 8, 12)
    add(Case("burst-span", "A burst longer than the span limit",
             frames("burst-span", d, 206, [60 * n for n in range(8)]), days=[d], see=[
                 "8 frames a minute apart: a burst holds at most 5 minutes, so frames 1-6 are one burst and frames"
                 " 7-8 another.",
             ]))
    d = date(2022, 8, 16)
    add(Case("burst-long", "A burst of 30 frames", frames("burst-long", d, 208, list(range(30))), days=[d], see=[
        "One burst memory of 30 frames a second apart; its frames show their place as a window of dots.",
    ]))

    d = date(2022, 8, 14)
    t = at(d, "14:00:00")
    s = "mira/features/burst-live"
    add(Case("burst-live", "A Live Photo between a burst's frames", [
        File(f"{s}/frame 1.jpg", partial(_frame, seed=207, frame=0, taken=t, lines=("burst-live", "frame 1"))),
        File(f"{s}/IMG_0300.HEIC", partial(_frame, seed=207, frame=1, taken=t + timedelta(seconds=1),
                                           lines=("burst-live", "Live, hold for Live"))),
        clip(f"{s}/IMG_0300.MOV", 2, "burst-live", "the video", apple_date=apple(t + timedelta(seconds=1))),
        File(f"{s}/frame 3.jpg", partial(_frame, seed=207, frame=2, taken=t + timedelta(seconds=2),
                                         lines=("burst-live", "frame 3"))),
    ], days=[d], see=["A burst of frames 1 and 3, and the Live Photo as its own memory that plays when held."]))

    # Duplicates -----------------------------------------------------------------------------------------------------
    d = date(2022, 9, 2)
    original = partial(_still, seed=210, taken=at(d, "10:00:00"), lines=("duplicate", "shown once"))
    add(Case("duplicate", "A byte-identical copy", [
        File("mira/features/duplicate/original.jpg", original),
        File("mira/features/duplicate/copy/original.jpg", original),
    ], days=[d], see=[
        "One memory, shown once.",
        "Work items, mira's crawl: `duplicates` counts the copy from the second crawl on. In the first, both copies"
        " race and one waits.",
    ]))

    # Orientation ----------------------------------------------------------------------------------------------------
    d = date(2021, 10, 2)
    add(Case("orientation", "EXIF orientations 1-8", [
        File(f"mira/features/orientation/orientation {n}.jpg",
             partial(_oriented, orientation=n, taken=at(d, f"10:{n * 5:02}:00"), lines=(f"orientation {n}",)))
        for n in range(1, 9)
    ], days=[d], see=["8 photos, each landscape and upright: the arrow points up and the text reads left to right."]))

    d = date(2021, 10, 8)
    s = "mira/features/large-jpeg"
    add(Case("large-jpeg", "Large JPEGs, decoded scaled", [
        File(f"{s}/stored 8000x5333 orientation 6.jpg", partial(
            _oriented, orientation=6, taken=at(d, "10:00:00"), lines=("orientation 6",), size=(5333, 8000))),
        File(f"{s}/panorama 12000x1000.jpg", partial(
            _oriented, orientation=1, taken=at(d, "10:05:00"), lines=("12000x1000 panorama",), size=(12000, 1000))),
    ], days=[d], see=[
        "2 photos, a portrait and a panorama, each upright: the arrow points up and the text reads left to right.",
        "Opened, each preview is sharp at its full long edge; the panorama's thumbnail fills the grid row's height.",
    ]))

    # Aspect ratios --------------------------------------------------------------------------------------------------
    d = date(2022, 5, 20)
    shapes = [(ratio, size_by_long_edge(ratio, FEATURE[0]), None) for ratio, _ in STANDARD]
    shapes += [(ratio, size_by_short_edge(ratio, FEATURE[0] // 2), kind) for ratio, kind in ODD]
    add(Case("aspect-ratios", "Every aspect ratio", [
        still(f"mira/features/aspect-ratios/{n + 1:02} {ratio[0]}-{ratio[1]}.jpg", 260 + n,
              at(d, f"10:{n * 5:02}:00"), "aspect-ratios", *shape(ratio, size, kind), size=size)
        for n, (ratio, size, kind) in enumerate(shapes)
    ], days=[d], see=[
        f"{len(shapes)} photos in this order, each labelled with its ratio and size: "
        + ", ".join(shape(ratio, size, kind)[0] for ratio, size, kind in shapes) + ".",
        "In the story each shows whole at its own shape, its label readable.",
    ]))

    d = date(2021, 10, 4)
    s = "mira/features/heif-transforms"
    add(Case("heif-transforms", "HEIF irot and imir", [
        File(f"{s}/irot 90.heic", partial(_oriented, orientation=6, taken=at(d, "10:00:00"), lines=("irot 90",))),
        File(f"{s}/irot 270.heic", partial(_oriented, orientation=8, taken=at(d, "10:05:00"), lines=("irot 270",))),
        File(f"{s}/imir.heic", partial(_oriented, orientation=2, taken=at(d, "10:10:00"), lines=("imir",))),
        File(f"{s}/irot imir.heic", partial(_oriented, orientation=5, taken=at(d, "10:15:00"),
                                            lines=("irot + imir",))),
        File(f"{s}/irot 90 exif 3.heic", partial(_oriented, orientation=6, taken=at(d, "10:20:00"),
                                                 lines=("irot 90, EXIF 3",), exif_after=3)),
        File(f"{s}/irot 90.avif", partial(_oriented, orientation=6, taken=at(d, "10:25:00"), lines=("AVIF irot 90",))),
    ], days=[d], see=[
        "6 HEIF photos, 5 HEIC and an AVIF, each landscape and upright, including the one whose EXIF says otherwise:"
        " the HEIF transforms win.",
    ]))

    d = date(2021, 10, 6)
    add(Case("rotated-video", "A rotated video", [
        File("mira/features/rotated-video/a.mp4", partial(
            _rotated_video, apple_date=apple(at(d, "10:00:00")), lines=("rotated",))),
    ], days=[d], see=["One portrait video that plays upright: the arrow points up."]))

    # Video ----------------------------------------------------------------------------------------------------------
    d = date(2021, 11, 2)
    add(Case("video-sound", "Videos with and without sound", [
        clip("mira/features/video-sound/sound.mp4", 4, "video-sound", "a 440 Hz tone", sound=True,
             apple_date=apple(at(d, "10:00:00"))),
        clip("mira/features/video-sound/silent.mp4", 4, "video-sound", "silent", apple_date=apple(at(d, "10:05:00"))),
    ], days=[d], see=["2 videos: one plays a tone when sound is on, one is silent."]))

    d = date(2021, 11, 4)
    add(Case("short-video", "A video shorter than a second", [
        clip("mira/features/short-video/a.mp4", 0.6, "short-video", "first frame", source="color=c=navy",
             apple_date=apple(at(d, "10:00:00"))),
    ], days=[d], see=["One 0.6-second video. Its poster is its first frame, as there is none at 1 second."]))

    d = date(2021, 11, 6)
    add(Case("long-video", "A video longer than the story's cap", [
        clip("mira/features/long-video/a.mp4", 130, size=(320, 240), rate=10, source="testsrc",
             apple_date=apple(at(d, "10:00:00"))),
    ], days=[d], see=["One 2:10 video with a running counter. The story moves on at 2:00, before it ends."]))

    # Leap days ------------------------------------------------------------------------------------------------------
    leap = [date(2021, 2, 28), date(2023, 2, 28), date(2024, 2, 28), date(2024, 2, 29), date(2025, 2, 28)]
    add(Case("leap-days", "28 and 29 February", [
        still(f"mira/features/leap-days/{day}.jpg", 220 + n, at(day, "12:00:00"), "leap-days", f"{day:%-d %B %Y}")
        for n, day in enumerate(leap)
    ], days=leap, where=["/day/2026-02-28", "/day/2028-02-28", "/day/2028-02-29"], see=[
        "/day/2026-02-28 (no 29th that year): 2025, 2024 (28 and 29 February), 2023, 2021.",
        "/day/2028-02-28: 2025, 2024 (28 February only), 2023, 2021.",
        "/day/2028-02-29: 29 February 2024 only.",
    ]))

    d = date(2021, 12, 2)
    years = [date(y, 12, 2) for y in range(2021, 2026)]
    add(Case("years", "Several years on one day", [
        *(still(f"mira/features/years/{day.year}.jpg", 230 + n, at(day, "09:00:00"), "years", f"{day.year}, 09:00")
          for n, day in enumerate(years)),
        still("mira/features/years/2024 later.jpg", 236, at(date(2024, 12, 2), "15:00:00"), "years", "2024, 15:00"),
    ], days=[d], see=[
        "Years newest first, 2025 to 2021; 2024 has 2 memories, 09:00 then 15:00.",
        "Star 2024's 15:00: it comes first in 2024.",
    ]))

    # Users ----------------------------------------------------------------------------------------------------------
    d = date(2024, 12, 4)
    shared = [partial(_still, seed=240 + n, taken=at(d, f"1{n}:00:00"), lines=("shared-day", f"photo {n + 1}"))
              for n in range(3)]
    add(Case("shared-day", "One day, two users", [
        *(File(f"mira/features/shared-day/photo {n + 1}.jpg", make) for n, make in enumerate(shared)),
        *(File(f"alice/2024/12/photo {n + 1}.jpg", make) for n, make in enumerate(shared[:2])),
        still("alice/2024/12/alice.jpg", 245, at(d, "13:00:00"), "shared-day", "alice's own"),
    ], days=[d], see=[
        "mira: photos 1-3. alice: photos 1 and 2 (the same bytes as mira's) and \"alice's own\".",
        "Hide photo 1 and star photo 2 as mira: alice's are unchanged. Neither sees the other's other days.",
        "The admin sees no memories at all.",
    ]))

    # Apple-only, from real samples ----------------------------------------------------------------------------------
    d = date(2025, 1, 10)
    bursts = sorted(p.name for p in SAMPLES.glob("burst-*.jpg")) or ["burst-1.jpg"]
    add(Case("apple-burst", "An Apple burst (MakerNote BurstUUID)", [
        File(f"mira/features/apple-burst/{name}", partial(_sample, name=name, day=d)) for name in bursts
    ], days=[d], samples=bursts, see=["One burst memory of the iPhone's frames, grouped by `BurstUUID`."]))
    d = date(2025, 1, 12)
    add(Case("iphone-heic", "Real iPhone HEICs", [
        File("mira/features/iphone-heic/portrait.heic", partial(_sample, name="portrait.heic", day=d)),
        File("mira/features/iphone-heic/IMG_2682.heic", partial(_sample, name="IMG_2682.heic", day=d)),
    ], days=[d], samples=["portrait.heic", "IMG_2682.heic"], see=["2 photos, upright, with the right aspect."]))
    d = date(2025, 1, 14)
    add(Case("iphone-live", "A real Live Photo", [
        File("mira/features/iphone-live/IMG_0001.HEIC", partial(_sample, name="live-photo.heic", day=d)),
        File("mira/features/iphone-live/IMG_0001.MOV", partial(_sample, name="live-photo.mov", day=d)),
    ], days=[d], samples=["live-photo.heic", "live-photo.mov"], see=["One Live Photo memory that plays when held."]))
    d = date(2025, 1, 16)
    add(Case("iphone-video", "A real portrait video", [
        File("mira/features/iphone-video/portrait.mov", partial(_sample, name="portrait-video.mov", day=d)),
    ], days=[d], samples=["portrait-video.mov"], see=["One portrait video that plays upright."]))

    # Scenario subjects ----------------------------------------------------------------------------------------------
    days = {}
    for n, scenario in enumerate(s for s in SCENARIOS if s.subjects):
        days[scenario.name] = (date(2021, 9, 10 + 2 * n), SEEDS[scenario.name])
    for scenario in SCENARIOS:
        add(scenario.case(*days[scenario.acts_on or scenario.name]))

    return table


# --- scenarios ---------------------------------------------------------------------------------------------------


@dataclass
class Scenario:
    name: str
    title: str
    before: str
    after: Expectation
    subjects: Callable[[str, date, int], list[File]] | None
    act: Callable[[str, date, int], None]
    acts_on: str | None = None
    hides: tuple[str, ...] = ()
    stars: tuple[str, ...] = ()

    def folder(self) -> str:
        return f"mira/features/scenarios/{self.acts_on or self.name}"

    def in_library(self, names: tuple[str, ...]) -> list[str]:
        """The files' paths as mira's library knows them."""
        return [f"{self.folder().removeprefix('mira/')}/{name}" for name in names]

    def before_line(self) -> str:
        done = [f"the command {does} {' and '.join(LABELS[name] for name in names)}"
                for does, names in (("hides", self.hides), ("stars", self.stars)) if names]
        return f"Before: {'; '.join([self.before, *done])}."

    def marked(self) -> tuple[tuple[str, ...], tuple[str, ...]]:
        """The folder's first files that are hidden and starred once it has run: a scenario that acts on another's folder
        finds them as that one left them."""
        base = scenario_named(self.acts_on or self.name)
        return base.hides, base.stars

    def after_line(self) -> str:
        return described(self.after, *self.marked())

    def commands(self) -> str:
        more = self.after.crawls - 1
        times = {0: "", 1: " and `scripts/testbed.sh crawl`"}.get(more, f" and `scripts/testbed.sh crawl` {more} times")
        return f"`scripts/testbed.sh {self.name}`{times}"

    def case(self, day: date, seed: int) -> Case:
        files = self.subjects(self.folder(), day, seed) if self.subjects else []
        return Case(f"scenario-{self.name}", self.title, files, days=[day], scenario=self.name,
                    group=self.acts_on and f"scenario-{self.acts_on}", see=[
                        self.before_line(), f"{self.commands()}, then: {self.after_line()}"])


def _mv(source: str, target: str) -> None:
    (ROOT / target).parent.mkdir(parents=True, exist_ok=True)
    os.replace(ROOT / source, ROOT / target)


def _cp(source: str, target: str) -> None:
    (ROOT / target).parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(ROOT / source, ROOT / target)


def _stash(path: str) -> None:
    _mv(path, f"{STASH}/{path}")


def _unstash(path: str, target: str | None = None) -> None:
    _mv(f"{STASH}/{path}", target or path)


def _two(folder: str, day: date, seed: int) -> list[File]:
    return [still(f"{folder}/a.jpg", seed, at(day, "10:00:00"), folder.rsplit("/", 1)[1], "a"),
            still(f"{folder}/b.jpg", seed + 1, at(day, "11:00:00"), folder.rsplit("/", 1)[1], "b")]


def _one(folder: str, day: date, seed: int) -> list[File]:
    return [still(f"{folder}/subject.jpg", seed, at(day, "10:00:00"), folder.rsplit("/", 1)[1], "subject")]


def _live(folder: str, day: date, seed: int, prefix: str = "") -> list[File]:
    t = at(day, "12:00:00")
    name = folder.rsplit("/", 1)[1]
    return [still(f"{folder}/{prefix}IMG_0500.HEIC", seed, t, name, "Live Photo"),
            clip(f"{folder}/{prefix}IMG_0500.MOV", 2, name, "first video", apple_date=apple(t))]


def _deletes(folder: str, day: date, seed: int) -> list[File]:
    return [*_one(folder, day, seed), *_live(folder, day, seed + 1),
            still(f"{folder}/undated.bmp", seed + 2, None, "delete", "undated .bmp", camera=None)]


def _edit(folder: str, day: date, seed: int) -> None:
    write(still(f"{folder}/subject.jpg", seed + 5, at(day, "10:00:00"), "edit", "subject, EDITED"))


def _swap(folder: str, *_) -> None:
    _mv(f"{folder}/a.jpg", f"{folder}/.swap.jpg")
    _mv(f"{folder}/b.jpg", f"{folder}/a.jpg")
    _mv(f"{folder}/.swap.jpg", f"{folder}/b.jpg")


def _newer_mov(folder: str, day: date, seed: int) -> None:
    _mv(f"{folder}/a/IMG_0500.HEIC", f"{folder}/b/IMG_0500.HEIC")
    write(clip(f"{folder}/b/IMG_0500.MOV", 2, "live-newer-mov", "NEWER video", apple_date=apple(at(day, "12:00:00"))))


def _first_mov(folder: str, *_) -> None:
    newer = [f"{folder}/b/{name}" for name in LIVE]
    if not all((ROOT / path).exists() for path in newer):
        sys.exit("No newer video to take away: run `scripts/testbed.sh live-newer-mov` first.")
    _mv(newer[0], f"{folder}/a/{LIVE[0]}")
    _stash(newer[1])


def _lock(folder: str, *_) -> None:
    (ROOT / f"{folder}/locked").chmod(0)
    if (ROOT / f"{folder}/gone.jpg").exists():
        _stash(f"{folder}/gone.jpg")


def _unlock(folder: str) -> bool:
    """Makes the folders inside the folder readable; whether any was not."""
    unlocked = False
    for here, folders, _ in os.walk(ROOT / folder):
        for path in (Path(here, name) for name in folders):
            if not os.access(path, os.R_OK | os.X_OK):
                path.chmod(0o755)
                unlocked = True
    return unlocked


def _end_lock(folder: str, *_) -> None:
    if not _unlock(folder):
        sys.exit("Nothing to unlock: run `scripts/testbed.sh incomplete-walk` first.")


LIVE = ("IMG_0500.HEIC", "IMG_0500.MOV")
LABELS = {"subject.jpg": "the subject", "IMG_0500.HEIC": "the Live Photo"}


def _deleted(folder: str) -> list[str]:
    return [f"{folder}/{name}" for name in ("subject.jpg", *LIVE, "undated.bmp")]


def _delete(folder: str, *_) -> None:
    for path in _deleted(folder):
        if (ROOT / path).exists():
            _stash(path)


def _restore(*names: str, elsewhere: bool = False) -> Callable[..., None]:
    def act(folder: str, *_) -> None:
        for name in names:
            stashed = f"{folder}/{name}"
            if not (ROOT / STASH / stashed).exists():
                sys.exit(f"Nothing to restore: run `scripts/testbed.sh delete` first ({stashed} is not stashed).")
        for name in names:
            _unstash(f"{folder}/{name}", f"{folder}/restored/{name}" if elsewhere else None)
    return act


SCENARIOS = [
    Scenario("move", "Scenario: move", "one subject",
             Expectation([Asset("moved/subject.jpg", of="subject.jpg")], Counts()),
             _one, lambda f, *_: _mv(f"{f}/subject.jpg", f"{f}/moved/subject.jpg"), stars=("subject.jpg",)),
    Scenario("copy", "Scenario: copy", "one subject",
             Expectation([Asset("subject.jpg")], Counts(copies=1)),
             _one, lambda f, *_: _cp(f"{f}/subject.jpg", f"{f}/subject copy.jpg")),
    Scenario("copy-over", "Scenario: copy over another file", "a and b",
             Expectation([Asset("a.jpg"), Asset("b.jpg", removed("Overwritten"))], Counts(soft_deleted=1, copies=1)),
             _two, lambda f, *_: _cp(f"{f}/a.jpg", f"{f}/b.jpg")),
    Scenario("move-over", "Scenario: move over another file", "a and b",
             Expectation([Asset("b.jpg", shows="a.jpg"), Asset("a.jpg", removed("Missing"))],
                         Counts(soft_deleted=1)),
             _two, lambda f, *_: _mv(f"{f}/a.jpg", f"{f}/b.jpg")),
    Scenario("edit", "Scenario: edit in place", "one subject",
             Expectation([Asset("subject.jpg", shows=NEW)], Counts(ingested=1)),
             _one, _edit, stars=("subject.jpg",)),
    Scenario("delete", "Scenario: delete", "the subject, the Live Photo and an undated .bmp",
             Expectation([Asset("subject.jpg", removed("Missing")),
                          Asset("IMG_0500.HEIC", removed("Missing"), live="IMG_0500.MOV"),
                          Asset("undated.bmp", removed("Missing"))], Counts(soft_deleted=4)),
             _deletes, _delete, hides=("subject.jpg", "IMG_0500.HEIC")),
    Scenario("restore", "Scenario: restore at its path", "run `delete`",
             Expectation([Asset("subject.jpg", HIDDEN),
                          Asset("IMG_0500.HEIC", removed("Missing"), live="IMG_0500.MOV"),
                          Asset("undated.bmp", removed("Missing"))], Counts(restored=1)),
             None, _restore("subject.jpg"), acts_on="delete"),
    Scenario("restore-elsewhere", "Scenario: restore elsewhere", "run `delete` and `restore`",
             Expectation([Asset("restored/IMG_0500.HEIC", HIDDEN, of="IMG_0500.HEIC", live="restored/IMG_0500.MOV"),
                          Asset("restored/IMG_0500.MOV", NOWHERE, of="IMG_0500.MOV"), Asset("subject.jpg", HIDDEN),
                          Asset("undated.bmp", removed("Missing"))], Counts(restored=2)),
             None, _restore(*LIVE, elsewhere=True), acts_on="delete"),
    Scenario("swap", "Scenario: swap two files", "a and b",
             Expectation([Asset("a.jpg", shows="b.jpg"), Asset("b.jpg", shows="a.jpg")], counts=None, crawls=2),
             _two, _swap),
    Scenario("live-delete-mov", "Scenario: delete a Live Photo's video", "one Live Photo",
             Expectation([Asset("IMG_0500.HEIC"), Asset("IMG_0500.MOV", NOWHERE)], Counts(soft_deleted=1)),
             _live, lambda f, *_: _stash(f"{f}/IMG_0500.MOV")),
    Scenario("live-newer-mov", "Scenario: a newer video for a Live Photo", "one Live Photo, \"first video\"",
             Expectation([Asset("b/IMG_0500.HEIC", of="a/IMG_0500.HEIC", live="b/IMG_0500.MOV"),
                          Asset("b/IMG_0500.MOV", NOWHERE, of=NEW),
                          Asset("a/IMG_0500.MOV", removed("Superseded"), thumbnail=False)], Counts(soft_deleted=1)),
             partial(_live, prefix="a/"), _newer_mov),
    Scenario("incomplete-walk", "Scenario: an unreadable folder", "kept and gone, and the locked folder's photo; nothing"
             " is swept, here or by any other scenario, until `incomplete-walk-end`",
             Expectation([Asset("kept.jpg"), Asset("gone.jpg"), Asset("locked/inside.jpg")],
                         Counts(skipped="IncompleteWalk")),
             lambda f, d, s: [still(f"{f}/kept.jpg", s, at(d, "09:00:00"), "incomplete-walk", "kept"),
                              still(f"{f}/gone.jpg", s + 1, at(d, "10:00:00"), "incomplete-walk", "gone"),
                              still(f"{f}/locked/inside.jpg", s + 2, at(d, "11:00:00"), "incomplete-walk", "locked")],
             _lock),
    Scenario("incomplete-walk-end", "Scenario: the folder readable again", "run `incomplete-walk`",
             Expectation([Asset("kept.jpg"), Asset("locked/inside.jpg"), Asset("gone.jpg", removed("Missing"))],
                         Counts(soft_deleted=1)),
             None, _end_lock, acts_on="incomplete-walk"),
    Scenario("live-first-mov", "Scenario: a Live Photo's first video again", "run `live-newer-mov`",
             Expectation([Asset("a/IMG_0500.HEIC", live="a/IMG_0500.MOV"),
                          Asset("b/IMG_0500.MOV", removed("Superseded"), of=NEW, thumbnail=False)], counts=None,
                         crawls=3, known=KnownFailure(1262, ["a/IMG_0500.HEIC", "b/IMG_0500.MOV"])),
             None, _first_mov, acts_on="live-newer-mov"),
]
SEEDS = {s.name: 300 + 10 * n for n, s in enumerate(SCENARIOS)}


def prepare(scenario: Scenario, files: list[File]) -> bool:
    """Puts the scenario's folder back to its files, its subjects; whether that changed anything."""
    folder = scenario.folder()
    changed = [_unlock(folder)]
    stash = ROOT / STASH
    for stashed in [p for p in (stash / folder).rglob("*") if p.is_file()]:
        _unstash(str(stashed.relative_to(stash)))
        changed.append(True)
    changed += [write(file)[1] for file in files]
    return any(changed) | (prune({f.path for f in files}, set(), (folder,)) > 0)


def scenario_named(name: str) -> Scenario:
    return next(s for s in SCENARIOS if s.name == name)


def prepare_named(name: str, zone: ZoneInfo) -> dict:
    """Prepares one scenario; one that acts on another's folder is left alone."""
    scenario = scenario_named(name)
    changed = bool(scenario.subjects) and prepare(scenario, _subjects(zone)[name])
    return {"changed": changed, "hide": scenario.in_library(scenario.hides), "star": scenario.in_library(scenario.stars)}


def prepare_ran(zone: ZoneInfo) -> dict:
    """Prepares every scenario marked as run; changed until the marks are emptied, once a crawl has read the folders."""
    ran, files = kept_folders(), _subjects(zone)
    for scenario in (s for s in SCENARIOS if s.subjects and s.folder() in ran):
        prepare(scenario, files[scenario.name])
    return {"changed": bool(ran), "hide": [], "star": []}


def _subjects(zone: ZoneInfo) -> dict[str | None, list[File]]:
    return {c.scenario: c.files for c in cases(zone)}


def runs(zone: ZoneInfo) -> list[dict]:
    year = datetime.now(zone).year
    days = {c.scenario: c.days[0] for c in cases(zone) if c.scenario}
    return [{"name": s.name, "date": f"{year}-{days[s.name]:%m-%d}", "crawls": s.after.crawls} for s in SCENARIOS]


def judged(name: str) -> list[str]:
    scenario = scenario_named(name)
    first, before, now = (json.loads((ROOT / SNAPSHOTS / f"{n}.json").read_text()) for n in ("first", "before", "now"))
    return [f"{name}: {difference}" for difference in
            judge(scenario.after, scenario.folder().removeprefix("mira/"), *scenario.marked(), first, before, now)]


# --- background --------------------------------------------------------------------------------------------------


def background(features: set[tuple[int, int]], reserved: set[date]) -> list[File]:
    """Memories on every other month-day of 2021-2025: a still each, and now and then a burst, Live Photo or video.

    Stills and bursts take a standard ratio; on each month's odd-shape day, each year's still takes its ODD shape.
    """
    odd = odd_days(features, reserved)
    files = []
    day = FIRST
    while day <= LAST:
        if (day.month, day.day) not in features and day not in reserved:
            files += _background_day(day, (day.month, day.day) in odd)
        day += timedelta(days=1)
    return files


def odd_shape(year: int) -> tuple[tuple[int, int], str]:
    """The ODD shape of a year's odd-shape stills, ODD repeating when the years outnumber it."""
    return ODD[(year - FIRST.year) % len(ODD)]


def odd_days(features: set[tuple[int, int]], reserved: set[date]) -> list[tuple[int, int]]:
    """The odd-shape days: each month's first month-day from ODD_DAY on that no case owns or reserves in any year."""
    taken = features | {(d.month, d.day) for d in reserved}
    return [(m, next(d for d in range(ODD_DAY, 29) if (m, d) not in taken)) for m in range(1, 13)]


def _background_day(day: date, odd: bool) -> list[File]:
    rng = random.Random(day.isoformat())
    seed = day.toordinal() * 10
    folder = f"mira/{day.year}/{day:%m}"
    title = f"{day:%-d %B %Y}"
    ratio = random.Random(f"{day.isoformat()} ratio").choices(*zip(*STANDARD))[0]
    size = size_by_long_edge(ratio, BACKGROUND[0])
    t = at(day, f"{8 + rng.randrange(4):02}:{rng.randrange(60):02}:00")
    if odd:
        shaped, kind = odd_shape(day.year)
        still_size = size_by_short_edge(shaped, BACKGROUND[0] // 2)
        lines = shape(shaped, still_size, kind)
    else:
        still_size, lines = size, ("still",)
    files = [still(f"{folder}/{t:%Y-%m-%d %H%M%S}.jpg", seed, t, title, *lines, size=still_size)]
    if rng.random() < 1 / 5:
        t = at(day, f"13:{rng.randrange(60):02}:00")
        files += [File(f"{folder}/{t:%Y-%m-%d %H%M%S} burst {n + 1}.jpg", partial(
            _frame, seed=seed + 1, frame=n, taken=t + timedelta(seconds=n), lines=(title, f"burst {n + 1} of 3"),
            size=size)) for n in range(3)]
    if rng.random() < 1 / 5:
        t = at(day, f"16:{rng.randrange(60):02}:00")
        name = f"{folder}/IMG_{day:%y%m%d}"
        files += [still(f"{name}.HEIC", seed + 2, t, title, "Live Photo", size=BACKGROUND),
                  clip(f"{name}.MOV", 1.5, title, "Live Photo video", size=(320, 240), apple_date=apple(t))]
    if rng.random() < 1 / 7:
        t = at(day, f"19:{rng.randrange(60):02}:00")
        files.append(clip(f"{folder}/{t:%Y-%m-%d %H%M%S}.mp4", 2, title, "video", size=(320, 240),
                          sound=rng.random() < 0.5, apple_date=apple(t)))
    return files


def alice_background() -> list[File]:
    return [still(f"alice/2024/{m:02}/2024-{m:02}-01.jpg", 400 + m, datetime(2024, m, 1, 12), "alice",
                  f"1 {date(2024, m, 1):%B} 2024", size=BACKGROUND) for m in range(1, 13)]


# --- writing -----------------------------------------------------------------------------------------------------


def write(file: File) -> tuple[str, bool, str | None]:
    """Makes the file and writes it where its bytes differ: its path, whether it was written, and its digest."""
    target = ROOT / file.path
    target.parent.mkdir(parents=True, exist_ok=True)
    if file.link is not None:
        if not target.is_symlink() or os.readlink(target) != file.link:
            target.unlink(missing_ok=True)
            target.symlink_to(file.link)
        return file.path, False, None
    part = target.with_name(f".{target.name}.part{target.suffix}")
    try:
        file.make(part)
        data = part.read_bytes()
        if target.exists() and target.read_bytes() == data:
            return file.path, False, _digest(data)
        os.replace(part, target)
        return file.path, True, _digest(data)
    finally:
        part.unlink(missing_ok=True)


def _digest(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


# --- recipes -----------------------------------------------------------------------------------------------------


def shared_recipe() -> str:
    """What every file may depend on beyond its own maker: the drawing helpers, the pinned tools and the samples."""
    here = Path(__file__).parent
    digest = hashlib.sha256()
    for path in [here / "drawing.py", here / "Dockerfile", *sorted(p for p in SAMPLES.rglob("*") if p.is_file())]:
        digest.update(f"{path.relative_to(here)}\n".encode())
        digest.update(path.read_bytes())
    return digest.hexdigest()


def recipe(file: File, shared: str) -> str:
    return _digest(f"{shared}\n{_describe(file.make)}".encode())


def _describe(value: object) -> str:
    if isinstance(value, partial):
        args = ", ".join(map(_describe, value.args))
        keywords = ", ".join(f"{k}={_describe(v)}" for k, v in sorted(value.keywords.items()))
        return f"partial({_describe(value.func)}; {args}; {keywords})"
    if inspect.isfunction(value):
        return _function(value)
    if inspect.ismodule(value) or inspect.isclass(value):
        return value.__name__
    if isinstance(value, dict):
        return "{" + ", ".join(f"{_describe(k)}: {_describe(v)}" for k, v in value.items()) + "}"
    if isinstance(value, (list, tuple)):
        return "[" + ", ".join(map(_describe, value)) + "]"
    return repr(value)


_DESCRIBING: set[str] = set()


@cache
def _function(fn: Callable) -> str:
    """A function of this file by its source, its defaults and every global it names; any other by its name."""
    if fn.__globals__ is not globals() or fn.__qualname__ in _DESCRIBING:
        return f"{fn.__module__}.{fn.__qualname__}"
    _DESCRIBING.add(fn.__qualname__)
    try:
        used = sorted(n for n in _names(fn.__code__) if n in fn.__globals__)
        return "\n".join([inspect.getsource(fn), _describe(fn.__defaults__), _describe(fn.__kwdefaults__),
                          *(f"{n}={_describe(fn.__globals__[n])}" for n in used)])
    finally:
        _DESCRIBING.discard(fn.__qualname__)


def _names(code) -> set[str]:
    return set(code.co_names).union(*(_names(c) for c in code.co_consts if inspect.iscode(c)))


def made() -> dict[str, list[str]]:
    """Each file's recipe and digest when it was last made."""
    record = ROOT / RECIPES
    return json.loads(record.read_text()) if record.exists() else {}


def unchanged(path: str, want: str, record: dict[str, list[str]]) -> bool:
    target = ROOT / path
    return (record.get(path, [None])[0] == want and target.is_file() and not target.is_symlink()
            and record[path][1] == _digest(target.read_bytes()))


def feature_days(table: list[Case]) -> set[tuple[int, int]]:
    """The month-days the covered cases own, those of their owned days or else their days; two cases sharing one is
    an error."""
    owners: dict[tuple[int, int], str] = {}
    for case in filter(Case.covered, table):
        for day in {(d.month, d.day) for d in case.owns or case.days}:
            owner = owners.setdefault(day, case.group or case.id)
            if owner != (case.group or case.id):
                sys.exit(f"{case.id} and {owner} share the month-day {day[0]:02}-{day[1]:02}")
    return set(owners)


def reserved_days(table: list[Case]) -> set[date]:
    return {d for case in table for d in case.reserve}


def library(table: list[Case]) -> list[File]:
    features = [f for case in table if case.covered() for f in case.files]
    return [*features, *background(feature_days(table), reserved_days(table)), *alice_background()]


def generate(zone: ZoneInfo, only_scenarios: bool = False) -> None:
    table = cases(zone)
    files = [f for case in table if case.scenario for f in case.files] if only_scenarios else library(table)
    paths = [f.path for f in files]
    duplicates = {p for p in paths if paths.count(p) > 1} if len(set(paths)) != len(paths) else set()
    if duplicates:
        sys.exit(f"Two cases write the same path: {sorted(duplicates)}")
    kept = kept_folders()
    files = [f for f in files if not inside(f.path, kept)]
    shared = shared_recipe()
    recipes = {f.path: recipe(f, shared) for f in files if f.make is not None}
    record = made()
    todo = [f for f in files if f.make is None or not unchanged(f.path, recipes[f.path], record)]
    with Pool() as pool:
        results = list(pool.imap_unordered(write, todo, chunksize=8))
    done = {f.path for f in todo}
    record = {p: record[p] for p in recipes if p not in done} | {p: [recipes[p], d] for p, _, d in results if d}
    (ROOT / RECIPES).write_text(json.dumps(record, sort_keys=True))
    written = sum(1 for _, w, _ in results if w)
    pruned = prune(set(paths), kept)
    print(f"{len(files)} files, {len(todo)} made, {written} written, {pruned} pruned,"
          f" {len(kept)} scenario folders kept.")


def kept_folders() -> set[str]:
    """The folders of the scenarios that have run."""
    marks = ROOT / MARKS
    return set(marks.read_text().splitlines()) if marks.exists() else set()


def inside(path: str, folders: set[str]) -> bool:
    return any(path.startswith(f"{folder}/") for folder in folders)


def prune(paths: set[str], kept: set[str], roots: tuple[str, ...] = LIBRARIES) -> int:
    """Removes every file, link and empty folder under the roots that is not among the paths, outside the kept folders."""
    stale = []
    for root in roots:
        for folder, folders, names in os.walk(ROOT / root):
            here = Path(folder)
            folders[:] = [n for n in folders if not inside(f"{(here / n).relative_to(ROOT)}/", kept)]
            for name in [*names, *(n for n in folders if (here / n).is_symlink())]:
                if str((here / name).relative_to(ROOT)) not in paths:
                    stale.append(here / name)
    for file in stale:
        file.unlink()
    for root in roots:
        for folder, folders, names in os.walk(ROOT / root, topdown=False):
            here = Path(folder)
            if here != ROOT / root and not os.listdir(here) and not inside(f"{here.relative_to(ROOT)}/", kept):
                here.rmdir()
    return len(stale)


# --- the storage-failure drill --------------------------------------------------------------------------------


def stage_video(share: Path, now: datetime) -> Path:
    """Writes a STAGED_SECONDS video labelled with the time, as the only file in the share's .incoming/."""
    incoming = share / STAGED
    incoming.mkdir(exist_ok=True)
    for old in incoming.iterdir():
        if not old.is_dir() or old.is_symlink():
            old.unlink()
    target = incoming / f"staged {now:%Y-%m-%d %H%M%S}.mp4"
    _video(target, STAGED_SECONDS, ("Staged video", f"{now:%Y-%m-%d %H:%M:%S} UTC"), size=STAGED_SIZE)
    return target


# --- checklist ---------------------------------------------------------------------------------------------------


def checklist(zone: ZoneInfo) -> str:
    year = datetime.now(zone).year
    table = cases(zone)
    standard = ", ".join(f"{w}:{h}" for (w, h), _ in STANDARD)
    odd = ", ".join(f"`/day/{year}-{m:02}-{d:02}`" for m, d in odd_days(feature_days(table), reserved_days(table)))
    shapes = ", ".join(
        f"{year}: {w}:{h} {kind}" for year in range(FIRST.year, LAST.year + 1) for (w, h), kind in [odd_shape(year)])
    lines = [
        "# Testbed checklist",
        "",
        "Generated by `tools/media/testbed.py`; don't edit. Sign in as mira unless a row says otherwise.",
        f"`TZ` is {zone.key}. A day's link opens its story in {year}, so every memory on it counts as an earlier year.",
        "",
        "## Every day",
        "",
        "- Home: On This Day has a story today, and the recent days row is full.",
        "- Any `/day/<date>` outside the feature days shows a still, and on some days a 3-frame burst, a Live Photo"
        f" or a short video. Its still and burst each take one of {standard}.",
        f"- Odd shapes, once a month: {odd}. Each year's still there: {shapes}. The story shows each whole, its"
        " label readable.",
        "",
        "## Feature days",
        "",
    ]
    for case in table:
        if case.scenario:
            continue
        lines += _row(case, year)
    lines += [
        "## Pages",
        "",
        "- Work items (the admin): one `Crawl` per user, `failed`, `skippedUnsupported`, `skippedLinks` and"
        " `duplicates` as the feature days above say. A `BurstDetection` and a `CompactPreview` follow each crawl.",
        "- Removed (mira): empty until a scenario removes something.",
        "",
        "## Scenarios",
        "",
        "`scripts/testbed.sh <scenario>` runs mira's crawl at once; `scripts/testbed.sh crawl` runs another. Run again,"
        " a scenario starts over from its Before state. A plain run keeps what a scenario changed (`scripts/testbed.sh"
        " --help`); `scripts/testbed.sh baseline` undoes it.",
        "",
    ]
    for case in table:
        if case.scenario:
            lines += _row(case, year)
    missing = [case for case in table if not case.covered()]
    lines += ["## Not covered", ""]
    lines += [f"- {case.title} ({case.id}): add {', '.join(f'`samples/{n}`' for n in case.samples)}." for case in
              missing] or ["- Nothing: every case has its files."]
    return "\n".join(lines) + "\n"


def _row(case: Case, year: int) -> list[str]:
    links = case.where or sorted({f"/day/{year}-{d:%m-%d}" for d in case.days})
    status = "" if case.covered() else " **(not covered)**"
    head = f"### {case.title}{status}"
    out = [head, "", f"`{case.id}` · " + " · ".join(f"`{link}`" for link in links)
           + (f" · memories of {', '.join(str(d.year) for d in case.days)}" if case.days else ""), ""]
    out += [f"- [ ] {line}" for line in case.see]
    return out + [""]


# --- entry -------------------------------------------------------------------------------------------------------


def main() -> None:
    parser = argparse.ArgumentParser()
    commands = parser.add_subparsers(dest="command", required=True)
    generated = commands.add_parser("generate")
    generated.add_argument("--scenarios", action="store_true")
    commands.add_parser("checklist")
    commands.add_parser("cases")
    commands.add_parser("scenarios")
    commands.add_parser("runs")
    prepared = commands.add_parser("prepare")
    prepared.add_argument("name", nargs="?", choices=[s.name for s in SCENARIOS])
    run = commands.add_parser("scenario")
    run.add_argument("name", choices=[s.name for s in SCENARIOS])
    judging = commands.add_parser("judge")
    judging.add_argument("name", choices=[s.name for s in SCENARIOS])
    staged = commands.add_parser("stage-video")
    staged.add_argument("share", type=Path)
    args = parser.parse_args()
    zone = ZoneInfo(os.environ.get("TZ") or "UTC")

    if args.command == "generate":
        generate(zone, args.scenarios)
    if args.command == "checklist" or args.command == "generate" and not args.scenarios:
        (ROOT / "CHECKLIST.md").write_text(checklist(zone))
    if args.command == "cases":
        print(json.dumps([c.id for c in cases(zone)]))
    if args.command == "prepare":
        print(json.dumps(prepare_named(args.name, zone) if args.name else prepare_ran(zone)))
    if args.command == "scenarios":
        print(json.dumps([s.name for s in SCENARIOS]))
    if args.command == "runs":
        print(json.dumps(runs(zone)))
    if args.command == "judge":
        for line in judged(args.name):
            print(line)
    if args.command == "scenario":
        scenario = scenario_named(args.name)
        day = next(c for c in cases(zone) if c.scenario == scenario.name).days[0]
        scenario.act(scenario.folder(), day, SEEDS[scenario.acts_on or scenario.name])
        if scenario.folder() not in kept_folders():
            with (ROOT / MARKS).open("a") as marks:
                marks.write(f"{scenario.folder()}\n")
        print(f"{scenario.title}: done. After {scenario.commands()}: {scenario.after_line()}")
        print(f"Look at /day/{datetime.now(zone).year}-{day:%m-%d} ({scenario.folder()}), Removed and Work items.")
    if args.command == "stage-video":
        target = stage_video(args.share, datetime.now(timezone.utc))
        print(f"staged {target.relative_to(args.share)}")


if __name__ == "__main__":
    main()
