import hashlib
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

from PIL import Image

from drawing import exif, save_image

SHOWCASE = Path(__file__).parent / "showcase.py"


def run(source: Path, library: Path, shot_day: str) -> subprocess.CompletedProcess:
    return subprocess.run([sys.executable, str(SHOWCASE), str(source), str(library), shot_day],
                          capture_output=True, text=True)


def dates(library: Path) -> list[str]:
    out = subprocess.run(["exiftool", "-q", "-s3", "-n", "-p", "$FileName $DateTimeOriginal", str(library)],
                         check=True, capture_output=True, text=True).stdout
    return sorted(out.splitlines())


def others(photo: Path) -> str:
    return subprocess.run(["exiftool", "-q", "-s", "-G0", "-GPS:all", "-Make", "-Model", "-XMP:all", "-IPTC:all",
                           "-AllDates", "--DateTimeOriginal", str(photo)],
                          check=True, capture_output=True, text=True).stdout


def digests(folder: Path) -> dict[str, str]:
    return {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in sorted(folder.iterdir())}


class ShowcaseTest(unittest.TestCase):
    """A source folder of six photos, each with a date, a position and a camera already in it."""

    def setUp(self) -> None:
        work = tempfile.TemporaryDirectory()
        self.addCleanup(work.cleanup)
        self.work = Path(work.name)
        self.source = self.work / "source"
        self.source.mkdir()
        for n in range(1, 7):
            save_image(Image.new("RGB", (64, 48), (n * 40, 90, 60)), self.source / f"{n:02}-meadow.jpg",
                       exif(taken="2001:02:03 04:05:06", make="Camera", gps=(47.37, 8.54)))
        (self.source / "README.md").write_text("# Credits\n")

    def redate(self, shot_day: str) -> Path:
        library = self.work / "library"
        self.assertEqual(0, run(self.source, library, shot_day).returncode)
        return library

    def test_each_photo_is_one_to_five_years_back_a_minute_apart_and_the_last_four_before_the_shot_day(self):
        self.assertEqual([
            "01-meadow.jpg 2025:12:14 12:00:00",
            "02-meadow.jpg 2024:12:14 12:01:00",
            "03-meadow.jpg 2023:12:13 12:02:00",
            "04-meadow.jpg 2022:12:12 12:03:00",
            "05-meadow.jpg 2021:12:11 12:04:00",
            "06-meadow.jpg 2025:12:10 12:05:00",
        ], dates(self.redate("2026-12-14")))

    def test_keeps_no_other_metadata_no_position_or_camera(self):
        self.assertEqual("", others(self.redate("2026-12-14") / "01-meadow.jpg"))

    def test_copies_only_the_photos(self):
        library = self.redate("2026-12-14")
        self.assertEqual([f"{n:02}-meadow.jpg" for n in range(1, 7)], sorted(p.name for p in library.iterdir()))

    def test_leaves_the_source_as_it_was(self):
        before = digests(self.source)
        self.redate("2026-12-14")
        self.assertEqual(before, digests(self.source))

    def test_a_leap_day_falls_back_to_28_february_in_other_years(self):
        self.assertEqual([
            "01-meadow.jpg 2027:02:28 12:00:00",
            "02-meadow.jpg 2026:02:28 12:01:00",
            "03-meadow.jpg 2025:02:28 12:02:00",
            "04-meadow.jpg 2024:02:27 12:03:00",
            "05-meadow.jpg 2023:02:26 12:04:00",
            "06-meadow.jpg 2027:02:25 12:05:00",
        ], dates(self.redate("2028-02-29")))

    def test_a_recent_day_before_1_january_falls_in_the_year_before(self):
        self.assertEqual([
            "01-meadow.jpg 2025:01:02 12:00:00",
            "02-meadow.jpg 2024:01:02 12:01:00",
            "03-meadow.jpg 2023:01:01 12:02:00",
            "04-meadow.jpg 2021:12:31 12:03:00",
            "05-meadow.jpg 2020:12:30 12:04:00",
            "06-meadow.jpg 2024:12:29 12:05:00",
        ], dates(self.redate("2026-01-02")))

    def test_a_shot_day_that_is_not_yyyy_mm_dd_fails(self):
        self.assertEqual(2, run(self.source, self.work / "bad", "14.12.2026").returncode)


if __name__ == "__main__":
    unittest.main()
