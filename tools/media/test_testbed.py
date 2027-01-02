import contextlib
import io
import json
import os
import re
import subprocess
import sys
import tempfile
import unittest
import zlib
from datetime import date, datetime, timedelta
from functools import partial
from pathlib import Path
from unittest import mock
from zoneinfo import ZoneInfo, available_timezones

import testbed
from testbed import Case, File

UTC = ZoneInfo("UTC")
TESTBED = Path(__file__).parent / "testbed.py"
BACKGROUND_STILL = re.compile(r"mira/(\d{4})/(\d{2})/(\d{4}-\d{2}-\d{2}) \d{6}\.jpg")


def every_day(first: date, last: date):
    day = first
    while day <= last:
        yield day
        day += timedelta(days=1)


class InRoot(unittest.TestCase):
    """Points the generator at an empty testbed folder of its own."""

    def setUp(self) -> None:
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.root = Path(folder.name)
        patcher = mock.patch.object(testbed, "ROOT", self.root)
        patcher.start()
        self.addCleanup(patcher.stop)


def text(path: str, content: str) -> File:
    return File(path, partial(testbed._text, content=content))


def case(name: str, *files: File, days=(), owns=(), group=None, samples=()) -> Case:
    return Case(name, name, list(files), see=[f"{name} shows"], days=list(days), owns=list(owns), group=group,
                samples=list(samples))


class TheLibrary(unittest.TestCase):

    def test_no_two_files_share_a_path(self):
        paths = [f.path for f in testbed.library(testbed.cases(UTC))]
        self.assertEqual(len(paths), len(set(paths)))

    def test_every_file_is_in_a_library_and_made_or_linked(self):
        for file in testbed.library(testbed.cases(UTC)):
            self.assertIn(file.path.split("/", 1)[0], testbed.LIBRARIES, file.path)
            self.assertNotEqual(file.make is None, file.link is None, file.path)

    def test_is_the_same_in_every_zone(self):
        shared = testbed.shared_recipe()

        def made_in(zone: str) -> dict[str, str | None]:
            return {f.path: f.link or testbed.recipe(f, shared) for f in testbed.library(testbed.cases(ZoneInfo(zone)))}

        utc = made_in("UTC")
        for zone in ("Pacific/Honolulu", "America/New_York", "Europe/Zurich", "Asia/Tokyo", "Pacific/Auckland",
                     "Pacific/Kiritimati"):
            with self.subTest(zone=zone):
                self.assertEqual(utc, made_in(zone))

    def test_no_zone_moves_a_feature_day_or_an_odd_shape_day(self):
        def days(zone: ZoneInfo):
            table = testbed.cases(zone)
            features, reserved = testbed.feature_days(table), testbed.reserved_days(table)
            return features, reserved, testbed.odd_days(features, reserved)

        utc = days(UTC)
        for zone in sorted(available_timezones()):
            with self.subTest(zone=zone):
                self.assertEqual(utc, days(ZoneInfo(zone)))

    def test_a_case_whose_day_moves_with_the_zone_shows_on_the_day_it_falls_on_there(self):
        def links(zone: str) -> dict[str, list[date]]:
            return {c.id: c.days for c in testbed.cases(ZoneInfo(zone)) if c.id in ("utc-date", "apple-date-no-offset")}

        self.assertEqual({"apple-date-no-offset": [date(2023, 4, 12)], "utc-date": [date(2023, 4, 15)]}, links("UTC"))
        self.assertEqual({"apple-date-no-offset": [date(2023, 4, 13)], "utc-date": [date(2023, 4, 16)]},
                         links("Pacific/Auckland"))

    def test_a_case_that_owns_days_owns_every_day_it_shows_on_in_any_zone(self):
        for zone in sorted(available_timezones()):
            for c in testbed.cases(ZoneInfo(zone)):
                if c.owns:
                    self.assertLessEqual(set(c.days), set(c.owns), f"{c.id} in {zone}")

    def test_each_scenario_has_its_own_day_and_one_shared_with_the_scenario_it_acts_on(self):
        days = {c.scenario: c.days for c in testbed.cases(UTC) if c.scenario}
        self.assertEqual([s.name for s in testbed.SCENARIOS], list(days))
        for scenario in testbed.SCENARIOS:
            if scenario.acts_on:
                self.assertEqual(days[scenario.acts_on], days[scenario.name], scenario.name)
        own = [d[0] for name, d in days.items() if not next(s for s in testbed.SCENARIOS if s.name == name).acts_on]
        self.assertEqual(len(own), len(set(own)))


class FeatureDays(unittest.TestCase):

    def test_are_every_covered_cases_month_days(self):
        table = [case("a", days=[date(2023, 4, 3), date(2024, 4, 3)]), case("b", days=[date(2022, 7, 9)])]
        self.assertEqual({(4, 3), (7, 9)}, testbed.feature_days(table))

    def test_are_a_cases_owned_days_in_place_of_its_days_when_it_names_them(self):
        table = [case("a", days=[date(2023, 4, 13)], owns=[date(2023, 4, 12), date(2023, 4, 13)])]
        self.assertEqual({(4, 12), (4, 13)}, testbed.feature_days(table))

    def test_two_cases_sharing_an_owned_month_day_fail(self):
        table = [case("a", days=[date(2023, 4, 13)]), case("b", days=[date(2023, 4, 12)], owns=[date(2023, 4, 13)])]
        with self.assertRaisesRegex(SystemExit, "b and a share the month-day 04-13"):
            testbed.feature_days(table)

    def test_leave_out_a_case_whose_samples_are_missing(self):
        table = [case("a", days=[date(2023, 4, 3)]), case("b", days=[date(2022, 7, 9)], samples=["absent.heic"])]
        self.assertEqual({(4, 3)}, testbed.feature_days(table))

    def test_two_cases_sharing_a_month_day_fail(self):
        table = [case("a", days=[date(2023, 4, 3)]), case("b", days=[date(2021, 4, 3)])]
        with self.assertRaisesRegex(SystemExit, "b and a share the month-day 04-03"):
            testbed.feature_days(table)

    def test_a_group_shares_its_month_day(self):
        table = [case("a", days=[date(2023, 4, 3)]), case("b", days=[date(2023, 4, 3)], group="a")]
        self.assertEqual({(4, 3)}, testbed.feature_days(table))


class Background(unittest.TestCase):

    def setUp(self) -> None:
        self.features = {(3, 2), (12, 2)}
        self.reserved = {date(2023, 4, 2)}
        self.files = testbed.background(self.features, self.reserved)
        self.stills = {m[3]: f for f in self.files if (m := BACKGROUND_STILL.fullmatch(f.path))}

    def test_a_still_on_every_day_of_2021_to_2025_but_the_feature_and_reserved_days(self):
        want = {d.isoformat() for d in every_day(date(2021, 1, 1), date(2025, 12, 31))
                if (d.month, d.day) not in self.features and d not in self.reserved}
        self.assertEqual(want, set(self.stills))

    def test_each_still_is_in_its_years_month_folder_and_dated_on_its_day(self):
        for day, file in self.stills.items():
            self.assertTrue(file.path.startswith(f"mira/{day[:4]}/{day[5:7]}/"), file.path)
            self.assertEqual(day, file.make.keywords["taken"].date().isoformat())

    def test_the_odd_shape_days_are_one_per_month_from_the_15th_past_any_feature_or_reserved_day(self):
        self.assertEqual([(1, 15), (2, 15), (3, 15), (4, 15), (5, 15), (6, 15), (7, 15), (8, 15), (9, 15), (10, 15),
                          (11, 15), (12, 16)], testbed.odd_days({(12, 15)}, {date(2022, 4, 10)}))
        self.assertEqual((4, 16), testbed.odd_days(set(), {date(2022, 4, 15)})[3])

    def test_each_years_odd_shape_still_takes_its_years_shape_with_a_320_short_edge(self):
        shapes = {2021: (4, 1, "4:1 panorama"), 2022: (8, 1, "8:1 panorama"), 2023: (21, 9, "21:9 ultra-wide"),
                  2024: (1, 6, "1:6 scrollshot"), 2025: (1, 10, "1:10 scrollshot")}
        odd = set(testbed.odd_days(self.features, self.reserved))
        seen = set()
        for day, file in self.stills.items():
            if (int(day[5:7]), int(day[8:])) not in odd:
                continue
            w, h, label = shapes[int(day[:4])]
            width, height = file.make.keywords["size"]
            self.assertEqual(320, min(width, height), file.path)
            self.assertAlmostEqual(w / h, width / height, delta=0.02 * w / h, msg=file.path)
            self.assertEqual((label, f"{width}x{height}"), file.make.keywords["lines"][1:], file.path)
            seen.add(int(day[:4]))
        self.assertEqual(set(shapes), seen)

    def test_every_other_still_takes_a_standard_ratio_with_a_640_long_edge(self):
        standard = [4 / 3, 3 / 4, 3 / 2, 2 / 3, 16 / 9, 9 / 16, 1]
        odd = set(testbed.odd_days(self.features, self.reserved))
        ratios = set()
        for day, file in self.stills.items():
            if (int(day[5:7]), int(day[8:])) in odd:
                continue
            width, height = file.make.keywords["size"]
            self.assertEqual(640, max(width, height), file.path)
            ratio = min(standard, key=lambda r: abs(r - width / height))
            self.assertAlmostEqual(ratio, width / height, delta=0.01, msg=file.path)
            ratios.add(ratio)
        self.assertEqual(set(standard), ratios)

    def test_some_days_add_a_three_frame_burst_a_live_photo_and_a_video(self):
        names = [f.path.rsplit("/", 1)[1] for f in self.files]
        bursts = [n for n in names if " burst " in n]
        self.assertTrue(bursts)
        self.assertEqual(len(bursts) // 3, len([n for n in bursts if n.endswith(" burst 1.jpg")]))
        self.assertEqual(len([n for n in names if n.endswith(".HEIC")]), len([n for n in names if n.endswith(".MOV")]))
        self.assertTrue([n for n in names if n.endswith(".HEIC")])
        self.assertTrue([n for n in names if n.endswith(".mp4")])

    def test_is_the_same_every_time(self):
        again = testbed.background(self.features, self.reserved)
        shared = testbed.shared_recipe()
        self.assertEqual([(f.path, testbed.recipe(f, shared)) for f in self.files],
                         [(f.path, testbed.recipe(f, shared)) for f in again])


class Recipes(unittest.TestCase):

    def test_a_recipe_is_the_same_every_time(self):
        file = testbed.still("mira/a.jpg", 1, datetime(2023, 1, 1, 9), "a")
        self.assertEqual(testbed.recipe(file, "shared"), testbed.recipe(testbed.still("mira/a.jpg", 1, datetime(
            2023, 1, 1, 9), "a"), "shared"))

    def test_a_recipe_changes_with_any_argument_of_its_maker_or_with_what_every_file_shares(self):
        file = testbed.still("mira/a.jpg", 1, datetime(2023, 1, 1, 9), "a")
        others = [testbed.still("mira/a.jpg", 2, datetime(2023, 1, 1, 9), "a"),
                  testbed.still("mira/a.jpg", 1, datetime(2023, 1, 1, 10), "a"),
                  testbed.still("mira/a.jpg", 1, datetime(2023, 1, 1, 9), "b"),
                  testbed.still("mira/a.jpg", 1, datetime(2023, 1, 1, 9), "a", size=(10, 10)),
                  testbed.clip("mira/a.jpg", 1, "a")]
        recipes = {testbed.recipe(file, "shared"), testbed.recipe(file, "other")}
        recipes |= {testbed.recipe(o, "shared") for o in others}
        self.assertEqual(2 + len(others), len(recipes))

    def test_what_every_file_shares_covers_the_drawing_helpers_the_image_and_the_samples(self):
        here = Path(testbed.__file__).parent
        reads = []
        real = Path.read_bytes
        with mock.patch.object(Path, "read_bytes", lambda p: reads.append(p.relative_to(here)) or real(p)):
            testbed.shared_recipe()
        self.assertEqual([Path("drawing.py"), Path("Dockerfile")], reads[:2])
        self.assertEqual(sorted(Path("samples", p.name) for p in (here / "samples").iterdir() if p.is_file()),
                         reads[2:])


class Writing(InRoot):

    def test_writes_a_file_and_its_digest(self):
        path, written, digest = testbed.write(text("mira/a/notes.txt", "one\n"))
        self.assertEqual(("mira/a/notes.txt", True), (path, written))
        self.assertEqual("one\n", (self.root / "mira/a/notes.txt").read_text())
        self.assertEqual("2c8b08da5ce60398e1f19af0e5dccc744df274b826abe585eaba68c525434806", digest)

    def test_leaves_a_file_whose_bytes_are_the_same(self):
        testbed.write(text("mira/notes.txt", "one\n"))
        os.utime(self.root / "mira/notes.txt", (0, 0))
        self.assertFalse(testbed.write(text("mira/notes.txt", "one\n"))[1])
        self.assertEqual(0, (self.root / "mira/notes.txt").stat().st_mtime)

    def test_replaces_a_file_whose_bytes_differ_and_leaves_no_part_file(self):
        testbed.write(text("mira/notes.txt", "one\n"))
        self.assertTrue(testbed.write(text("mira/notes.txt", "two\n"))[1])
        self.assertEqual("two\n", (self.root / "mira/notes.txt").read_text())
        self.assertEqual(["notes.txt"], os.listdir(self.root / "mira"))

    def test_leaves_no_part_file_when_the_maker_fails(self):
        def fail(target: Path) -> None:
            target.write_text("half")
            raise OSError("disk full")
        with self.assertRaises(OSError):
            testbed.write(File("mira/notes.txt", fail))
        self.assertEqual([], os.listdir(self.root / "mira"))

    def test_links_a_link_and_points_a_wrong_one_again(self):
        self.assertEqual(("mira/link.jpg", False, None), testbed.write(File("mira/link.jpg", link="kept.jpg")))
        self.assertEqual("kept.jpg", os.readlink(self.root / "mira/link.jpg"))
        testbed.write(File("mira/link.jpg", link="other.jpg"))
        self.assertEqual("other.jpg", os.readlink(self.root / "mira/link.jpg"))

    def test_a_still_records_its_date_and_camera(self):
        testbed.write(testbed.still("mira/a.jpg", 1, datetime(2023, 4, 3, 9, 30), "a", size=(64, 48)))
        tags = subprocess.run(["exiftool", "-s3", "-DateTimeOriginal", "-Make", "-Model", "-ImageSize",
                               str(self.root / "mira/a.jpg")], check=True, capture_output=True, text=True).stdout
        self.assertEqual("2023:04:03 09:30:00\nAnichron\nTestbed Camera\n64x48\n", tags)

    def test_a_tiled_tiff_holds_its_picture_and_its_date(self):
        from PIL import Image, ImageChops
        from drawing import labelled, scene
        target = self.root / "tiled.tiff"
        testbed._tiled_tiff(target, 3, datetime(2024, 3, 8, 8, 50), ("one",))
        with Image.open(target) as image:
            self.assertEqual("raw", image.tile[0][0])
            self.assertGreater(len(image.tile), 1)
            self.assertIsNone(ImageChops.difference(image.convert("RGB"), labelled(scene(3, testbed.FEATURE), "one")).getbbox())
            self.assertEqual("2024:03:08 08:50:00", image.getexif().get_ifd(0x8769)[0x9003])

    def test_an_oversized_png_declares_its_side_in_a_valid_header(self):
        make = partial(testbed._still, seed=1, taken=None, lines=("a",), size=(64, 48))
        testbed.write(File("mira/a.png", partial(testbed._oversized, make=make, side=50_000)))
        result = subprocess.run(["exiftool", "-s3", "-validate", "-warning", "-ImageSize", str(self.root / "mira/a.png")],
                                check=True, capture_output=True, text=True)
        self.assertEqual("OK\n50000x50000\n", result.stdout)
        header = (self.root / "mira/a.png").read_bytes()[12:33]
        self.assertEqual(zlib.crc32(header[:17]), int.from_bytes(header[17:], "big"))

    def test_unchanged_only_when_its_recipe_and_its_bytes_are_as_last_made(self):
        _, _, digest = testbed.write(text("mira/notes.txt", "one\n"))
        record = {"mira/notes.txt": ["recipe", digest]}
        self.assertTrue(testbed.unchanged("mira/notes.txt", "recipe", record))
        self.assertFalse(testbed.unchanged("mira/notes.txt", "another", record))
        self.assertFalse(testbed.unchanged("mira/gone.txt", "recipe", {"mira/gone.txt": ["recipe", digest]}))
        (self.root / "mira/notes.txt").write_text("edited\n")
        self.assertFalse(testbed.unchanged("mira/notes.txt", "recipe", record))
        (self.root / "mira/notes.txt").unlink()
        (self.root / "mira/one.txt").write_text("one\n")
        (self.root / "mira/notes.txt").symlink_to("one.txt")
        self.assertFalse(testbed.unchanged("mira/notes.txt", "recipe", record))


class Generating(InRoot):

    def generate(self, *table: Case) -> str:
        out = io.StringIO()
        with (mock.patch.object(testbed, "cases", lambda zone: list(table)),
              mock.patch.object(testbed, "background", lambda features, reserved: []),
              mock.patch.object(testbed, "alice_background", lambda: []),
              contextlib.redirect_stdout(out)):
            testbed.generate(UTC)
        return out.getvalue()

    def files(self) -> set[str]:
        return {str(p.relative_to(self.root)) for p in self.root.rglob("*") if p.is_file() or p.is_symlink()}

    def test_writes_every_case_and_records_each_recipe(self):
        out = self.generate(case("a", text("mira/a/one.txt", "1"), File("mira/a/link.txt", link="one.txt")),
                            case("b", text("alice/b/two.txt", "2")))
        self.assertEqual({"mira/a/one.txt", "mira/a/link.txt", "alice/b/two.txt", ".recipes.json"}, self.files())
        recipes = json.loads((self.root / ".recipes.json").read_text())
        self.assertEqual({"mira/a/one.txt", "alice/b/two.txt"}, set(recipes))
        self.assertEqual("3 files, 3 made, 2 written, 0 pruned, 0 scenario folders kept.\n", out)

    def test_makes_again_only_what_changed(self):
        self.generate(case("a", text("mira/one.txt", "1"), text("mira/two.txt", "2")))
        (self.root / "mira/two.txt").write_text("edited")
        out = self.generate(case("a", text("mira/one.txt", "1"), text("mira/two.txt", "2"),
                                 text("mira/three.txt", "3")))
        self.assertEqual("3 files, 2 made, 2 written, 0 pruned, 0 scenario folders kept.\n", out)
        self.assertEqual("2", (self.root / "mira/two.txt").read_text())

    def test_two_cases_writing_one_path_fail(self):
        with self.assertRaisesRegex(SystemExit, r"Two cases write the same path: \['mira/one.txt'\]"):
            self.generate(case("a", text("mira/one.txt", "1")), case("b", text("mira/one.txt", "2")))

    def test_prunes_what_no_case_writes_and_its_empty_folders(self):
        self.generate(case("a", text("mira/old/one.txt", "1"), File("mira/old/link", link="one.txt"),
                           text("mira/new/two.txt", "2")))
        (self.root / "stash").mkdir()
        (self.root / "stash/keep.txt").write_text("stashed")
        out = self.generate(case("a", text("mira/new/two.txt", "2")))
        self.assertEqual({"mira/new/two.txt", "stash/keep.txt", ".recipes.json"}, self.files())
        self.assertFalse((self.root / "mira/old").exists())
        self.assertIn(", 2 pruned,", out)

    def test_keeps_the_folders_of_the_scenarios_that_have_run(self):
        self.generate(case("a", text("mira/s/one.txt", "1"), text("mira/t/two.txt", "2")))
        (self.root / "mira/s/one.txt").rename(self.root / "mira/s/moved.txt")
        (self.root / "mira/s/empty").mkdir()
        (self.root / ".scenarios").write_text("mira/s\n")
        out = self.generate(case("a", text("mira/s/one.txt", "1"), text("mira/t/two.txt", "2")))
        self.assertEqual({"mira/s/moved.txt", "mira/t/two.txt", ".recipes.json", ".scenarios"}, self.files())
        self.assertTrue((self.root / "mira/s/empty").is_dir())
        self.assertEqual("1 files, 0 made, 0 written, 0 pruned, 1 scenario folders kept.\n", out)


class Checklist(unittest.TestCase):

    def checklist(self, zone: str = "UTC", samples: Path | None = None) -> str:
        class Then(datetime):
            @classmethod
            def now(cls, tz=None):
                return datetime(2026, 12, 18, 12, tzinfo=tz)

        with (mock.patch.object(testbed, "datetime", Then),
              mock.patch.object(testbed, "SAMPLES", samples or testbed.SAMPLES)):
            return testbed.checklist(ZoneInfo(zone))

    def section(self, text: str, heading: str) -> str:
        return text.split(f"\n## {heading}\n", 1)[1].split("\n## ", 1)[0]

    def test_names_the_zone_and_the_year_its_links_open(self):
        text = self.checklist("Europe/Zurich")
        self.assertTrue(text.startswith("# Testbed checklist\n"))
        self.assertIn("`TZ` is Europe/Zurich. A day's link opens its story in 2026,", text)

    def test_lists_the_odd_shape_days_and_each_years_shape(self):
        every_day_section = self.section(self.checklist(), "Every day")
        self.assertIn("`/day/2026-01-15`", every_day_section)
        self.assertEqual(12, len(re.findall(r"`/day/2026-\d\d-\d\d`", every_day_section)))
        self.assertIn("2021: 4:1 panorama, 2022: 8:1 panorama, 2023: 21:9 ultra-wide, 2024: 1:6 scrollshot,"
                      " 2025: 1:10 scrollshot.", every_day_section)

    def test_each_feature_case_has_a_row_with_its_links_and_years(self):
        features = self.section(self.checklist(), "Feature days")
        self.assertIn("### Every photo format\n\n`photo-formats` · `/day/2026-03-02` · memories of 2024\n\n"
                      "- [ ] 9 photos",
                      features)
        self.assertIn("`leap-days` · `/day/2026-02-28` · `/day/2028-02-28` · `/day/2028-02-29` · memories of 2021,"
                      " 2023, 2024, 2024, 2025", features)
        self.assertIn("`undated` · `/undated`\n", features)
        titles = re.findall(r"^### (.+)$", features, re.MULTILINE)
        self.assertEqual([c.title for c in testbed.cases(UTC) if not c.scenario], titles)

    def test_each_scenario_has_a_row_with_its_command(self):
        scenarios = self.section(self.checklist(), "Scenarios")
        titles = re.findall(r"^### (.+)$", scenarios, re.MULTILINE)
        self.assertEqual([s.title for s in testbed.SCENARIOS], titles)
        self.assertIn("- [ ] `scripts/testbed.sh move`, then: `moved/subject.jpg` is on its day: the asset of"
                      " `subject.jpg`, still starred. Work items, mira's crawl: nothing changed.\n", scenarios)

    def test_a_scenarios_row_names_its_further_crawls(self):
        scenarios = self.section(self.checklist(), "Scenarios")
        self.assertIn("- [ ] `scripts/testbed.sh swap` and `scripts/testbed.sh crawl`, then: `a.jpg` is", scenarios)
        self.assertIn("- [ ] `scripts/testbed.sh live-first-mov` and `scripts/testbed.sh crawl` 2 times, then: ", scenarios)

    def test_a_scenario_on_anothers_folder_finds_what_that_one_hid(self):
        row = next(line for line in self.section(self.checklist(), "Scenarios").splitlines() if "restore`, then" in line)
        self.assertIn("`IMG_0500.HEIC` is in Removed as Missing: Live with `IMG_0500.MOV`, still hidden.", row)

    def test_a_known_failures_row_names_its_issue(self):
        self.assertIn("Known failure (#1262): not yet so for `a/IMG_0500.HEIC`, `b/IMG_0500.MOV`.\n",
                      self.section(self.checklist(), "Scenarios"))

    def test_a_scenarios_before_line_says_what_its_command_hides_and_stars(self):
        scenarios = self.section(self.checklist(), "Scenarios")
        self.assertIn("- [ ] Before: one subject; the command stars the subject.\n", scenarios)
        self.assertIn("- [ ] Before: the subject, the Live Photo and an undated .bmp; the command hides the subject and"
                      " the Live Photo.\n", scenarios)
        self.assertIn("- [ ] Before: a and b.\n", scenarios)

    def test_a_zone_moves_only_the_text(self):
        self.assertIn("One video at 14:00: its movie header's 12:00 UTC, read in `TZ` (Europe/Zurich).",
                      self.checklist("Europe/Zurich"))

    def test_with_every_sample_nothing_is_uncovered(self):
        self.assertTrue(self.checklist().endswith("## Not covered\n\n- Nothing: every case has its files.\n"))

    def test_without_the_samples_the_apple_cases_are_uncovered(self):
        with tempfile.TemporaryDirectory() as empty:
            text = self.checklist(samples=Path(empty))
        self.assertIn("### Real iPhone HEICs **(not covered)**", text)
        self.assertIn("- A real portrait video (iphone-video): add `samples/portrait-video.mov`.",
                      self.section(text, "Not covered"))


class Commands(InRoot):

    def run_testbed(self, *args: str) -> subprocess.CompletedProcess:
        env = {**os.environ, "TESTBED_ROOT": str(self.root), "TZ": "UTC"}
        return subprocess.run([sys.executable, str(TESTBED), *args], capture_output=True, text=True, env=env)

    def subjects(self, name: str) -> None:
        for file in next(c for c in testbed.cases(UTC) if c.scenario == name).files:
            testbed.write(file)

    def test_scenarios_prints_their_names(self):
        result = self.run_testbed("scenarios")
        self.assertEqual(["move", "copy", "copy-over", "move-over", "edit", "delete", "restore", "restore-elsewhere",
                          "swap", "live-delete-mov", "live-newer-mov", "incomplete-walk", "incomplete-walk-end",
                          "live-first-mov"],
                         json.loads(result.stdout))

    def test_cases_prints_every_case_id_a_scenarios_included(self):
        ids = json.loads(self.run_testbed("cases").stdout)
        self.assertEqual([c.id for c in testbed.cases(UTC)], ids)
        self.assertLessEqual({"photo-formats", "undated", "iphone-heic", "scenario-delete", "scenario-incomplete-walk-end"},
                             set(ids))

    def test_the_names_need_only_the_standard_library(self):
        code = ("import sys\n"
                "for name in ('PIL', 'pillow_heif', 'numpy', 'drawing'): sys.modules[name] = None\n"
                "import testbed\n"
                "for command in ('cases', 'scenarios', 'runs'):\n"
                "    sys.argv = ['testbed.py', command]\n"
                "    testbed.main()\n")
        result = subprocess.run([sys.executable, "-c", code], capture_output=True, text=True, cwd=TESTBED.parent)
        self.assertEqual(0, result.returncode, result.stderr)

    def test_checklist_writes_only_the_checklist(self):
        self.assertEqual(0, self.run_testbed("checklist").returncode)
        self.assertEqual(["CHECKLIST.md"], os.listdir(self.root))
        self.assertTrue((self.root / "CHECKLIST.md").read_text().startswith("# Testbed checklist\n"))

    def test_a_scenario_acts_on_its_folder_and_marks_it_kept_once(self):
        self.subjects("copy")
        folder = self.root / "mira/features/scenarios/copy"
        result = self.run_testbed("scenario", "copy")
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertEqual((folder / "subject.jpg").read_bytes(), (folder / "subject copy.jpg").read_bytes())
        self.assertIn("Scenario: copy: done.", result.stdout)
        self.run_testbed("scenario", "copy")
        self.assertEqual("mira/features/scenarios/copy\n", (self.root / ".scenarios").read_text())

    def test_delete_stashes_and_restore_brings_back(self):
        self.subjects("delete")
        folder = "mira/features/scenarios/delete"
        self.run_testbed("scenario", "delete")
        self.assertEqual({"subject.jpg", "IMG_0500.HEIC", "IMG_0500.MOV", "undated.bmp"},
                         set(os.listdir(self.root / "stash" / folder)))
        self.assertEqual([], os.listdir(self.root / folder))
        self.run_testbed("scenario", "restore-elsewhere")
        self.assertEqual({"IMG_0500.HEIC", "IMG_0500.MOV"}, set(os.listdir(self.root / folder / "restored")))
        self.run_testbed("scenario", "restore")
        self.assertTrue((self.root / folder / "subject.jpg").is_file())
        self.assertEqual({"undated.bmp"}, set(os.listdir(self.root / "stash" / folder)))

    def contents(self, folder: str) -> dict[str, bytes]:
        root = self.root / folder
        return {str(p.relative_to(root)): p.read_bytes() for p in root.rglob("*") if p.is_file()}

    def test_prepare_puts_every_scenario_back_to_its_subjects(self):
        for scenario in (s for s in testbed.SCENARIOS if s.subjects):
            with self.subTest(scenario=scenario.name):
                self.subjects(scenario.name)
                before = self.contents(scenario.folder())
                self.assertEqual(0, self.run_testbed("scenario", scenario.name).returncode)
                result = self.run_testbed("prepare", scenario.name)
                self.assertEqual(0, result.returncode, result.stderr)
                self.assertTrue(json.loads(result.stdout)["changed"])
                self.assertEqual(before, self.contents(scenario.folder()))
                self.assertEqual({}, self.contents(f"stash/{scenario.folder()}"))
                self.assertFalse(json.loads(self.run_testbed("prepare", scenario.name).stdout)["changed"])

    def test_prepare_removes_the_folders_a_scenario_added(self):
        self.subjects("delete")
        self.run_testbed("scenario", "delete")
        self.run_testbed("scenario", "restore-elsewhere")
        self.run_testbed("prepare", "delete")
        self.assertEqual({"subject.jpg", "IMG_0500.HEIC", "IMG_0500.MOV", "undated.bmp"},
                         set(os.listdir(self.root / "mira/features/scenarios/delete")))

    def test_prepare_gives_the_paths_the_before_state_hides_and_stars_in_miras_library(self):
        def before(name: str) -> dict:
            self.subjects(name)
            return json.loads(self.run_testbed("prepare", name).stdout)

        folder = "features/scenarios"
        self.assertEqual({"changed": False, "star": [],
                          "hide": [f"{folder}/delete/subject.jpg", f"{folder}/delete/IMG_0500.HEIC"]}, before("delete"))
        self.assertEqual({"changed": False, "star": [f"{folder}/move/subject.jpg"], "hide": []}, before("move"))
        self.assertEqual({"changed": False, "star": [f"{folder}/edit/subject.jpg"], "hide": []}, before("edit"))
        self.assertEqual({"changed": False, "star": [], "hide": []}, before("copy"))

    def test_prepare_leaves_a_scenario_that_acts_on_another_alone(self):
        self.subjects("delete")
        self.run_testbed("scenario", "delete")
        result = self.run_testbed("prepare", "restore")
        self.assertEqual({"changed": False, "hide": [], "star": []}, json.loads(result.stdout))
        self.assertEqual({}, self.contents("mira/features/scenarios/delete"))

    def test_prepare_without_a_name_undoes_every_scenario_that_ran_until_the_marks_are_emptied(self):
        for name in ("move", "delete", "incomplete-walk"):
            self.subjects(name)
            self.run_testbed("scenario", name)
        self.run_testbed("scenario", "restore-elsewhere")
        self.assertTrue(json.loads(self.run_testbed("prepare").stdout)["changed"])
        folder = "mira/features/scenarios"
        self.assertEqual({"subject.jpg"}, set(self.contents(f"{folder}/move")))
        self.assertEqual({"subject.jpg", "IMG_0500.HEIC", "IMG_0500.MOV", "undated.bmp"},
                         set(self.contents(f"{folder}/delete")))
        self.assertEqual({"kept.jpg", "gone.jpg", "locked/inside.jpg"}, set(self.contents(f"{folder}/incomplete-walk")))
        self.assertTrue(json.loads(self.run_testbed("prepare").stdout)["changed"])
        (self.root / ".scenarios").write_text("")
        self.assertEqual({"changed": False, "hide": [], "star": []}, json.loads(self.run_testbed("prepare").stdout))

    def test_incomplete_walk_locks_the_folder_and_its_end_unlocks_it(self):
        self.subjects("incomplete-walk")
        folder = self.root / "mira/features/scenarios/incomplete-walk"
        for _ in range(2):
            self.assertEqual(0, self.run_testbed("scenario", "incomplete-walk").returncode)
            self.assertEqual(0, (folder / "locked").stat().st_mode & 0o777)
            self.assertFalse((folder / "gone.jpg").exists())
        self.assertEqual(0, self.run_testbed("scenario", "incomplete-walk-end").returncode)
        self.assertEqual({"kept.jpg", "locked/inside.jpg"}, set(self.contents("mira/features/scenarios/incomplete-walk")))
        result = self.run_testbed("scenario", "incomplete-walk-end")
        self.assertEqual(1, result.returncode)
        self.assertIn("Nothing to unlock: run `scripts/testbed.sh incomplete-walk` first", result.stderr)

    def test_restore_with_nothing_stashed_fails(self):
        result = self.run_testbed("scenario", "restore")
        self.assertEqual(1, result.returncode)
        self.assertIn("Nothing to restore: run `scripts/testbed.sh delete` first", result.stderr)
        self.assertFalse((self.root / ".scenarios").exists())

    def test_a_wrong_scenario_name_lists_them(self):
        result = self.run_testbed("scenario", "nope")
        self.assertEqual(2, result.returncode)
        self.assertIn("(choose from 'move', 'copy',", result.stderr)

    def test_the_first_video_comes_back_only_after_a_newer_one(self):
        self.subjects("live-newer-mov")
        folder = "mira/features/scenarios/live-newer-mov"
        before = self.contents(folder)
        result = self.run_testbed("scenario", "live-first-mov")
        self.assertEqual(1, result.returncode)
        self.assertIn("run `scripts/testbed.sh live-newer-mov` first", result.stderr)
        self.run_testbed("scenario", "live-newer-mov")
        self.assertEqual(0, self.run_testbed("scenario", "live-first-mov").returncode)
        self.assertEqual(before, self.contents(folder))

    def test_runs_prints_each_scenarios_date_this_year_and_its_crawls(self):
        listed = {run["name"]: run for run in json.loads(self.run_testbed("runs").stdout)}
        self.assertEqual([s.name for s in testbed.SCENARIOS], list(listed))
        year = datetime.now(UTC).year
        self.assertEqual({"name": "move", "date": f"{year}-09-10", "crawls": 1}, listed["move"])
        self.assertEqual((listed["delete"]["date"], 1), (listed["restore"]["date"], listed["restore"]["crawls"]))
        self.assertEqual((2, 3), (listed["swap"]["crawls"], listed["live-first-mov"]["crawls"]))

    def test_generate_for_the_scenarios_writes_only_their_files(self):
        self.assertEqual(0, self.run_testbed("generate", "--scenarios").returncode)
        files = {str(p.relative_to(self.root)) for p in self.root.rglob("*") if p.is_file()}
        self.assertEqual({f.path for c in testbed.cases(UTC) if c.scenario for f in c.files} | {".recipes.json"}, files)

    def judged(self, starred: bool) -> list[str]:
        folder, crawl = "features/scenarios/move", {
            "ingested": 0, "failed": 0, "duplicates": {"copiesWithin": 0},
            "reconciliation": {"softDeleted": 0, "autoRestored": 0, "skippedBecause": None}}
        asset = {"id": "1", "hash": "A", "hidden": False}
        lists = {"hidden": [], "removed": [], "unserved": [], "crawl": crawl}
        first = {"assets": [{**asset, "path": f"{folder}/subject.jpg", "starred": False}], "day": [], **lists}
        now = {"assets": [{**asset, "path": f"{folder}/moved/subject.jpg", "starred": starred}], "day": [{"id": "1", "livePhotoVideoUrl": None, "proxies": {"thumbnail": "proxies/1/thumbnail"}}],
               **lists}
        (self.root / ".check").mkdir(exist_ok=True)
        for name, content in (("first", first), ("before", first), ("now", now)):
            (self.root / ".check" / f"{name}.json").write_text(json.dumps(content))
        result = self.run_testbed("judge", "move")
        self.assertEqual(0, result.returncode, result.stderr)
        return result.stdout.splitlines()

    def test_judge_prints_nothing_when_a_scenario_did_what_it_declares(self):
        self.assertEqual([], self.judged(starred=True))

    def test_judge_prints_each_difference_under_its_scenarios_name(self):
        self.assertEqual(["move: `moved/subject.jpg` lost its star"], self.judged(starred=False))

    def test_a_mark_names_only_files_its_scenario_declares(self):
        for scenario in (s for s in testbed.SCENARIOS if s.after.known):
            self.assertLessEqual(set(scenario.after.known.wrong), {asset.path for asset in scenario.after.files})



class StagedVideo(unittest.TestCase):

    def setUp(self) -> None:
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.share = Path(folder.name)
        self.now = datetime(2026, 12, 24, 9, 5, 7)

    def test_is_the_only_file_in_incoming_and_holds_the_time(self):
        incoming = self.share / ".incoming"
        incoming.mkdir()
        (incoming / "staged 2026-12-23 080000.mp4").write_bytes(b"old")
        (incoming / "kept").mkdir()
        made = []
        with mock.patch.object(testbed, "_video", lambda target, *args, **options: (made.append((target, args, options)),
                                                                                     target.write_bytes(b"new"))):
            target = testbed.stage_video(self.share, self.now)
        self.assertEqual(incoming / "staged 2026-12-24 090507.mp4", target)
        self.assertEqual(["kept", "staged 2026-12-24 090507.mp4"], sorted(os.listdir(incoming)))
        self.assertEqual([(target, (120, ("Staged video", "2026-12-24 09:05:07 UTC")), {"size": (1920, 1080)})], made)

    def test_makes_incoming_and_writes_a_video_there(self):
        with mock.patch.object(testbed, "STAGED_SECONDS", 1), mock.patch.object(testbed, "STAGED_SIZE", (160, 120)):
            target = testbed.stage_video(self.share, self.now)
        self.assertEqual(b"ftyp", target.read_bytes()[4:8])
        self.assertEqual([".incoming"], os.listdir(self.share))


if __name__ == "__main__":
    unittest.main()
