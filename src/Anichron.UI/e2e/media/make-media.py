"""Writes the made-up E2E library into mira/ (README.md)."""

import sys
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[4] / "tools" / "media"))

from drawing import burst_frame, exif, scene, video  # noqa: E402

library = Path(__file__).parent / "mira"
size = (1200, 900)
make, model = "Anichron", "Test Camera"


def camera(taken: str) -> bytes:
    return exif(taken, make=make, model=model)


def still(name: str, seed: int, taken: str) -> None:
    scene(seed, size).save(library / name, quality=88, exif=camera(taken))


def burst(names: list[str], seed: int, taken: list[str]) -> None:
    for frame, (name, at) in enumerate(zip(names, taken)):
        burst_frame(seed, frame, size).save(library / name, quality=88, exif=camera(at))


library.mkdir(exist_ok=True)
still("2025-06-13 garden.jpg", 1, "2025:06:13 12:00:00")
still("2025-06-15 kite.jpg", 2, "2025:06:15 12:00:00")
burst(
    [f"2025-06-15 waves {n}.jpg" for n in (1, 2, 3)],
    3,
    [f"2025:06:15 13:00:0{n}" for n in (0, 1, 2)],
)
scene(4, size).save(library / "2024-06-15 lantern.heic", quality=80, exif=camera("2024:06:15 12:00:00"))
video(library / "2024-06-15 lantern.mov", 2, size=(640, 480), rate=30, created="2024-06-15T12:00:00Z")
video(library / "2024-06-15 tone.mp4", 3, size=(640, 480), rate=30, sound=True, created="2024-06-15T13:00:00Z")
scene(5, size).save(library / "lighthouse.jpg", quality=88)
