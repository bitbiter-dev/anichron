"""Copies the showcase photos into a library, each dated to the shot day one to five years back (showcase/README.md).

usage: python showcase.py <source> <library> <shot day YYYY-MM-DD>
"""

import argparse
import calendar
import shutil
from datetime import date, datetime
from pathlib import Path

from drawing import exif_clock, exiftool

YEARS = 5


def taken(shot_day: date, years_back: int) -> datetime:
    year = shot_day.year - years_back
    day = 28 if (shot_day.month, shot_day.day) == (2, 29) and not calendar.isleap(year) else shot_day.day
    return datetime(year, shot_day.month, day, 12)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("library", type=Path)
    parser.add_argument("shot_day", type=date.fromisoformat)
    arguments = parser.parse_args()
    arguments.library.mkdir(parents=True, exist_ok=True)
    for n, photo in enumerate(sorted(arguments.source.glob("*.jpg"))):
        copy = arguments.library / photo.name
        shutil.copyfile(photo, copy)
        at = taken(arguments.shot_day, 1 + n % YEARS)
        exiftool(copy, "-all=", "--icc_profile:all", f"-DateTimeOriginal={exif_clock(at)}")


if __name__ == "__main__":
    main()
