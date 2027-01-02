import copy
import unittest

from expectations import (HIDDEN, NEW, NOWHERE, ON_ITS_DAY, Asset, Counts, Expectation, KnownFailure, described, judge,
                          removed)

FOLDER = "features/scenarios/trip"


def row(name: str, number: int, content: str, **marks) -> dict:
    return {"id": f"id-{number}", "path": f"{FOLDER}/{name}", "hash": content, "deleted": False, "liked": False,
            "starred": False, "hidden": False, **marks}


def item(number: int, live: int | None = None, **more) -> dict:
    return {"id": f"id-{number}", "livePhotoVideoUrl": live and f"proxies/id-{live}/video?v=1",
            "proxies": {"thumbnail": f"proxies/id-{number}/thumbnail?v=1"}, **more}


def crawl(ingested=0, soft_deleted=0, restored=0, skipped=None, copies=0, failed=0) -> dict:
    return {"ingested": ingested, "failed": failed, "duplicates": {"copiesWithin": copies, "pairsAcross": 0},
            "reconciliation": {"softDeleted": soft_deleted, "autoRestored": restored, "skippedBecause": skipped}}


def snapshot(*assets: dict, day=(), hidden=(), removed=(), unserved=(), crawled=None) -> dict:
    return {"assets": list(assets), "day": list(day), "hidden": list(hidden), "removed": list(removed),
            "unserved": list(unserved), "crawl": crawled or crawl()}


class Judging(unittest.TestCase):

    def setUp(self) -> None:
        self.first = snapshot(row("a.jpg", 1, "A"), row("b.jpg", 2, "B"))

    def judge(self, expected: Expectation, now: dict, hides=(), stars=(), before=None, first=None) -> list[str]:
        first = first or self.first
        return judge(expected, FOLDER, hides, stars, first, before or first, now)

    def same(self, *differences: str, now: dict, files=(Asset("a.jpg"), Asset("b.jpg")), counts=Counts(), known=None,
             **more) -> None:
        self.assertEqual(list(differences), self.judge(Expectation(list(files), counts, known=known), now, **more))

    def test_what_is_as_declared_has_no_difference(self):
        self.same(now=snapshot(row("a.jpg", 1, "A"), row("b.jpg", 2, "B"), day=[item(1), item(2)]))

    def test_a_file_in_another_list_says_both(self):
        self.same("`a.jpg` is in Removed as Missing, not on its day", "`b.jpg` is in no list, not on its day",
                  now=snapshot(row("a.jpg", 1, "A"), row("b.jpg", 2, "B"), removed=[item(1, reason="Missing")]))

    def test_a_file_in_two_lists_says_both(self):
        self.same("`a.jpg` is on its day and in Hidden, not on its day",
                  now=snapshot(row("a.jpg", 1, "A"), row("b.jpg", 2, "B"), day=[item(1), item(2)], hidden=[item(1)]))

    def test_the_reason_it_is_in_removed_for_counts(self):
        self.same("`b.jpg` is in Removed as Missing, not in Removed as Overwritten",
                  files=[Asset("a.jpg"), Asset("b.jpg", removed("Overwritten"))],
                  now=snapshot(row("a.jpg", 1, "A"), row("b.jpg", 2, "B"), day=[item(1)],
                               removed=[item(2, reason="Missing")]))

    def test_a_file_without_an_asset_and_an_asset_no_entry_names(self):
        self.same("`b.jpg` has no asset", "`c.jpg` is an asset that no entry names",
                  now=snapshot(row("a.jpg", 1, "A"), row("c.jpg", 2, "B"), day=[item(1), item(2)]))

    def test_a_moved_file_keeps_its_asset(self):
        files = [Asset("moved/a.jpg", of="a.jpg"), Asset("b.jpg")]
        b = row("b.jpg", 2, "B")
        self.same(files=files, now=snapshot(row("moved/a.jpg", 1, "A"), b, day=[item(1), item(2)]))
        self.same("`moved/a.jpg` is a new asset, not the asset of `a.jpg`", files=files,
                  now=snapshot(row("moved/a.jpg", 3, "A"), b, day=[item(3), item(2)]))

    def test_an_asset_expected_to_be_new_is_not_a_first_files(self):
        files = [Asset("a.jpg", of=NEW, shows="a.jpg"), Asset("b.jpg")]
        self.same("`a.jpg` is the asset of `a.jpg`, not a new asset", files=files,
                  now=snapshot(row("a.jpg", 1, "A"), row("b.jpg", 2, "B"), day=[item(1), item(2)]))
        self.same(files=files, now=snapshot(row("a.jpg", 3, "A"), row("b.jpg", 2, "B"), day=[item(3), item(2)]))

    def test_a_file_shows_its_own_content_unless_another_is_declared(self):
        swapped = snapshot(row("a.jpg", 1, "B"), row("b.jpg", 2, "new"), day=[item(1), item(2)])
        self.same(files=[Asset("a.jpg", shows="b.jpg"), Asset("b.jpg", shows=NEW)], now=swapped)
        self.same("`a.jpg` shows `b.jpg`'s content, not its own content", "`b.jpg` shows new content, not its own content", now=swapped)
        self.same("`b.jpg` shows its own content, not new content",
                  files=[Asset("a.jpg"), Asset("b.jpg", shows=NEW)],
                  now=snapshot(row("a.jpg", 1, "A"), row("b.jpg", 2, "B"), day=[item(1), item(2)]))

    def test_of_two_assets_at_one_path_the_declared_one_is_compared_and_the_other_named(self):
        self.same("`b.jpg` is an asset that no entry names",
                  now=snapshot(row("a.jpg", 1, "A"), row("b.jpg", 9, "X"), row("b.jpg", 2, "B"), day=[item(1), item(2)]))

    def test_a_live_photo_plays_the_declared_video_which_needs_no_entry(self):
        first = snapshot(row("p.heic", 1, "P"), row("p.mov", 2, "V"))
        now = snapshot(row("p.heic", 1, "P"), row("p.mov", 2, "V"), day=[item(1, live=2)])
        self.same(files=[Asset("p.heic", live="p.mov")], now=now, first=first)
        self.same("`p.heic` is Live with `p.mov`, not without a video", files=[Asset("p.heic"), Asset("p.mov", NOWHERE)],
                  now=now, first=first)
        now["day"] = [item(1), item(2)]
        self.same("`p.heic` is without a video, not Live with `p.mov`", "`p.mov` is on its day, not in no list",
                  files=[Asset("p.heic", live="p.mov")], now=now, first=first)

    def test_a_live_photos_video_is_itself_unless_an_entry_says_otherwise(self):
        first = snapshot(row("p.heic", 1, "P"), row("p.mov", 2, "V"))
        photo = Asset("p.heic", live="p.mov")
        now = snapshot(row("p.heic", 1, "P"), row("p.mov", 3, "W"), day=[item(1, live=3)])
        self.same("`p.mov` is a new asset, not the asset of `p.mov`", "`p.mov` shows new content, not its own content",
                  files=[photo], now=now, first=first)
        self.same(files=[photo, Asset("p.mov", NOWHERE, of=NEW)], now=now, first=first)
        now["assets"][1]["hash"] = "V"
        self.same("`p.mov` shows `p.mov`'s content, not new content",
                  files=[photo, Asset("p.mov", NOWHERE, of=NEW)], now=now, first=first)
        now["unserved"] = ["proxies/id-3/video?v=1"]
        self.same("`p.heic`'s video is not served", files=[photo, Asset("p.mov", NOWHERE, of=NEW, shows="p.mov")],
                  now=now, first=first)

    def test_counts_left_out_are_zero(self):
        now = snapshot(row("a.jpg", 1, "A"), day=[item(1)], crawled=crawl(ingested=1))
        self.assertEqual(["the crawl: 1 ingested, not 0"], self.judge(Expectation([Asset("a.jpg")]), now))

    def test_a_first_files_asset_keeps_the_star_and_hidden_state_the_command_gave_it(self):
        files = [Asset("a.jpg", HIDDEN), Asset("b.jpg", removed("Missing"))]
        now = snapshot(row("a.jpg", 1, "A", hidden=True), row("b.jpg", 2, "B", starred=True), hidden=[item(1)],
                       removed=[item(2, reason="Missing")])
        self.same(files=files, now=now, hides=["a.jpg"], stars=["b.jpg"])
        self.same("`a.jpg` is hidden, which no command did", "`b.jpg` lost its star",
                  files=files, now=snapshot(row("a.jpg", 1, "A", hidden=True), row("b.jpg", 2, "B"),
                                            hidden=[item(1)], removed=[item(2, reason="Missing")]), stars=["b.jpg"])
        self.same("`b.jpg` is starred, which no command did", "`b.jpg` is no longer hidden", files=files, now=now,
                  hides=["a.jpg", "b.jpg"])

    def test_the_crawls_counts_are_those_declared_and_the_others_zero(self):
        rows = [row("a.jpg", 1, "A"), row("b.jpg", 2, "B")]
        listed = {"day": [item(1), item(2)]}
        before = snapshot(crawled=crawl(copies=4))
        self.same(counts=Counts(ingested=1, soft_deleted=2, restored=3, skipped="IncompleteWalk", copies=1),
                  before=before, now=snapshot(*rows, **listed, crawled=crawl(1, 2, 3, "IncompleteWalk", 5)))
        self.same("the crawl: 1 ingested, not 0", "the crawl: 2 soft-deleted, not 0", "the crawl: 3 restored, not 0",
                  "the crawl: missing files skipped because of `EmptyRoot`, not looked for",
                  "the crawl: -1 more copies, not 0", "the crawl: 1 failed, not 0",
                  before=before, now=snapshot(*rows, **listed, crawled=crawl(1, 2, 3, "EmptyRoot", 3, 1)))

    def test_a_crawl_without_its_duplicate_report_differs(self):
        now = snapshot(row("a.jpg", 1, "A"), row("b.jpg", 2, "B"), day=[item(1), item(2)])
        now["crawl"]["duplicates"] = None
        self.same("the crawl: no duplicate report", now=now)

    def test_open_counts_are_not_compared_but_a_failed_file_is(self):
        rows = [row("a.jpg", 1, "A"), row("b.jpg", 2, "B")]
        self.same(counts=None, now=snapshot(*rows, day=[item(1), item(2)], crawled=crawl(5, 5, 5)))
        self.same("the crawl: 1 failed, not 0", counts=None,
                  now=snapshot(*rows, day=[item(1), item(2)], crawled=crawl(failed=1)))

    def test_a_listed_item_without_its_thumbnail_differs(self):
        self.same("`a.jpg`'s thumbnail is not served",
                  now=snapshot(row("a.jpg", 1, "A"), row("b.jpg", 2, "B"), day=[item(1), item(2)], unserved=["proxies/id-1/thumbnail?v=1"]))

    def test_a_file_declared_without_a_thumbnail_has_none(self):
        rows = [row("a.jpg", 1, "A"), row("b.jpg", 2, "B")]
        bare = {"proxies": {"thumbnail": None}}
        self.same(files=[Asset("a.jpg"), Asset("b.jpg", thumbnail=False)],
                  now=snapshot(*rows, day=[item(1), item(2, **bare)]))
        self.same("`a.jpg` has no thumbnail", "`b.jpg` has a thumbnail",
                  files=[Asset("a.jpg"), Asset("b.jpg", thumbnail=False)],
                  now=snapshot(*rows, day=[item(1, **bare), item(2)]))

    def test_another_folders_assets_are_not_compared(self):
        other = {**row("x.jpg", 7, "X"), "path": "features/scenarios/trip-2/x.jpg"}
        self.same(now=snapshot(row("a.jpg", 1, "A"), row("b.jpg", 2, "B"), other, day=[item(1), item(2)],
                               hidden=[item(7)]))

    def test_a_marked_file_that_is_wrong_passes_and_the_others_are_compared_as_always(self):
        known = KnownFailure(12, ["a.jpg"])
        self.same(known=known, counts=None, now=snapshot(row("a.jpg", 1, "A"), row("b.jpg", 2, "B"), day=[item(2)]))
        self.same("`b.jpg` is in no list, not on its day", known=known, counts=None,
                  now=snapshot(row("a.jpg", 1, "A"), row("b.jpg", 2, "B")))

    def test_a_mark_that_outlived_its_bug_fails(self):
        self.same("`a.jpg` is as declared: take it out of the mark of #12", known=KnownFailure(12, ["a.jpg", "b.jpg"]),
                  counts=None, now=snapshot(row("a.jpg", 1, "A"), row("b.jpg", 2, "B"), day=[item(1)]))

    def test_the_snapshots_are_left_as_they_are(self):
        now = snapshot(row("a.jpg", 1, "A"), row("b.jpg", 2, "B"))
        kept = copy.deepcopy(now)
        self.judge(Expectation([Asset("a.jpg")]), now)
        self.assertEqual(kept, now)


class Describing(unittest.TestCase):

    def described(self, *files: Asset, counts=None, known=None, hides=(), stars=()) -> str:
        return described(Expectation(list(files), counts, known=known), hides, stars)

    def test_each_file_is_a_sentence(self):
        self.assertEqual("`a.jpg` is on its day. `b.jpg` is in Hidden. `c.jpg` is in Removed as Missing."
                         " `d.jpg` is in no list.",
                         self.described(Asset("a.jpg", ON_ITS_DAY), Asset("b.jpg", HIDDEN),
                                        Asset("c.jpg", removed("Missing")), Asset("d.jpg", NOWHERE)))

    def test_a_sentence_says_what_is_not_as_it_was(self):
        self.assertEqual("`m/a.jpg` is on its day: the asset of `a.jpg`, still starred. `b.jpg` is on its day: a new"
                         " asset, showing `a.jpg`'s content, Live with `b.mov`. `c.jpg` is in Removed as Missing:"
                         " showing new content, without a thumbnail, still hidden. `d.jpg` is in Hidden.",
                         self.described(Asset("m/a.jpg", of="a.jpg"), Asset("b.jpg", of=NEW, shows="a.jpg", live="b.mov"),
                                        Asset("c.jpg", removed("Missing"), shows=NEW, thumbnail=False), Asset("d.jpg", HIDDEN),
                                        stars=["a.jpg"], hides=["c.jpg", "d.jpg"]))

    def test_the_crawl_is_the_last_sentence(self):
        self.assertEqual("`a.jpg` is on its day. Work items, mira's crawl: 1 ingested, 2 soft-deleted, 3 restored, 1 more"
                         " copy, missing files skipped because of `IncompleteWalk`.",
                         self.described(Asset("a.jpg"), counts=Counts(1, 2, 3, "IncompleteWalk", 1)))
        self.assertEqual("Work items, mira's crawl: nothing changed.", self.described(counts=Counts()))

    def test_a_mark_names_its_issue_and_the_files_it_is_wrong_for(self):
        self.assertEqual("`a.jpg` is on its day. Known failure (#12): not yet so for `a.jpg`, `b.jpg`.",
                         self.described(Asset("a.jpg"), known=KnownFailure(12, ["a.jpg", "b.jpg"])))


if __name__ == "__main__":
    unittest.main()
