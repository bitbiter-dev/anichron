"""Copies the showcase photos into a library dated around the shot day (showcase/README.md).

Each photo is one to five years back, n minutes past noon for the n-th in name order, so the order holds; the last RECENT in name order fall one to RECENT days before the shot
day, so Home's recent days have memories too.

usage: python showcase.py <source> <library> <shot day YYYY-MM-DD>
"""

import argparse
import calendar
import shutil
from datetime import date, datetime, timedelta
from pathlib import Path

from drawing import exif_clock, exiftool

YEARS = 5
RECENT = 4


def taken(day: date, years_back: int, minute: int) -> datetime:
    year = day.year - years_back
    leap_day_lost = (day.month, day.day) == (2, 29) and not calendar.isleap(year)
    return datetime(year, day.month, 28 if leap_day_lost else day.day, 12, minute)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("library", type=Path)
    parser.add_argument("shot_day", type=date.fromisoformat)
    arguments = parser.parse_args()
    arguments.library.mkdir(parents=True, exist_ok=True)
    photos = sorted(arguments.source.glob("*.jpg"))
    for n, photo in enumerate(photos):
        days_back = max(0, n - (len(photos) - RECENT) + 1)
        at = taken(arguments.shot_day - timedelta(days=days_back), 1 + n % YEARS, n)
        copy = arguments.library / photo.name
        shutil.copyfile(photo, copy)
        exiftool(copy, "-all=", "--icc_profile:all", f"-DateTimeOriginal={exif_clock(at)}")


if __name__ == "__main__":
    main()
