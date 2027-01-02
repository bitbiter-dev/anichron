"""What holds after a scenario: how testbed.py's scenarios declare it, the checklist's sentences for it, and the
comparison with what a stack shows (`scripts/testbed.sh check`). Standard library only.
"""

import re
from dataclasses import dataclass, field
from typing import NamedTuple, Sequence

NEW = "<new>"


class Place(NamedTuple):
    """The list an asset is in; `reason` is why it is in Removed."""
    list: str | None
    reason: str | None = None

    def __str__(self) -> str:
        return {"day": "on its day", "hidden": "in Hidden", "removed": f"in Removed as {self.reason}",
                None: "in no list"}[self.list]


ON_ITS_DAY = Place("day")
HIDDEN = Place("hidden")
NOWHERE = Place(None)


def removed(reason: str) -> Place:
    return Place("removed", reason)


@dataclass(frozen=True)
class Asset:
    """An asset of the scenario's folder, every path as the folder knows it.

    `of` is the first file it is the asset of, `shows` the one whose content it shows; either may be NEW. By default
    both are the file at its own path. `live` is its video, in no list and unchanged unless an entry of its own says
    otherwise. A video that was one has no thumbnail.
    """
    path: str
    place: Place = ON_ITS_DAY
    of: str | None = None
    shows: str | None = None
    live: str | None = None
    thumbnail: bool = True

    def first(self) -> str:
        return self.of or self.path

    def content(self) -> str:
        return self.shows or self.first()


@dataclass(frozen=True)
class Counts:
    """The last crawl's result; `copies` is the change from the crawl before."""
    ingested: int = 0
    soft_deleted: int = 0
    restored: int = 0
    skipped: str | None = None
    copies: int = 0


@dataclass(frozen=True)
class KnownFailure:
    """The open bug that keeps these entries from holding; each must be wrong until its mark goes."""
    issue: int
    wrong: Sequence[str]


@dataclass(frozen=True)
class Expectation:
    """Every asset of the folder after `crawls` crawls, and the last one's counts, None when they are not compared."""
    files: Sequence[Asset]
    counts: Counts | None = field(default_factory=Counts)
    crawls: int = 1
    known: KnownFailure | None = None


# --- sentences ---------------------------------------------------------------------------------------------------


def described(expected: Expectation, hides: Sequence[str], stars: Sequence[str]) -> str:
    sentences = [_sentence(asset, hides, stars) for asset in expected.files]
    if expected.counts:
        sentences.append(f"Work items, mira's crawl: {_counted(expected.counts)}.")
    if expected.known:
        wrong = ", ".join(f"`{name}`" for name in expected.known.wrong)
        sentences.append(f"Known failure (#{expected.known.issue}): not yet so for {wrong}.")
    return " ".join(sentences)


def _sentence(asset: Asset, hides: Sequence[str], stars: Sequence[str]) -> str:
    details = []
    if asset.of:
        details.append(_identity(asset.of))
    if asset.shows:
        details.append(f"showing {_content(asset.shows)}")
    if asset.live:
        details.append(_live(asset.live))
    if not asset.thumbnail:
        details.append("without a thumbnail")
    if asset.first() in stars:
        details.append("still starred")
    if asset.first() in hides and asset.place != HIDDEN:
        details.append("still hidden")
    return f"`{asset.path}` is {asset.place}{': ' if details else ''}{', '.join(details)}."


def _counted(counts: Counts) -> str:
    parts = [f"{n} {what}" for n, what in ((counts.ingested, "ingested"), (counts.soft_deleted, "soft-deleted"),
                                           (counts.restored, "restored"), (counts.copies, "more copy")) if n]
    return ", ".join([*parts, *([_skipped(counts.skipped)] if counts.skipped else [])]) or "nothing changed"


def _identity(first: str) -> str:
    return "a new asset" if first == NEW else f"the asset of `{first}`"


def _content(first: str) -> str:
    return "new content" if first == NEW else f"`{first}`'s content"


def _live(video: str | None) -> str:
    return f"Live with `{video}`" if video else "without a video"


def _skipped(reason: str) -> str:
    return f"missing files skipped because of `{reason}`"


# --- comparison --------------------------------------------------------------------------------------------------


def judge(expected: Expectation, folder: str, hides: Sequence[str], stars: Sequence[str], first: dict, before: dict,
          now: dict) -> list[str]:
    """Each difference between the expectation and the snapshot `now`.

    `first` is the snapshot before any scenario, `before` the one whose crawl came before the last one. The folder is as
    mira's library knows it; `hides` and `stars` are the first files the command hid and starred.
    """
    seen = _Seen(folder, {asset.path for asset in expected.files}, hides, stars, first, now)
    wrong = expected.known.wrong if expected.known else ()
    differences = []
    for asset in expected.files:
        found = seen.compare(asset)
        if asset.path not in wrong:
            differences += found
        elif not found:
            differences.append(f"`{asset.path}` is as declared: take it out of the mark of #{expected.known.issue}")
    return [*differences, *seen.unnamed(), *_crawl(expected.counts, before["crawl"], now["crawl"])]


class _Seen:
    """A snapshot's assets of one folder, by their path in it."""

    def __init__(self, folder: str, named: set[str], hides: Sequence[str], stars: Sequence[str], first: dict,
                 now: dict) -> None:
        self.named, self.hides, self.stars = named, hides, stars
        self.first = {name: asset for name, asset in _inside(folder, first["assets"])}
        self.names = {asset["id"]: name for name, asset in _inside(folder, now["assets"])}
        self.assets = {asset["id"]: asset for asset in now["assets"]}
        self.left = list(self.names)
        self.unserved = now["unserved"]
        self.items = {}
        self.places: dict[str, list[Place]] = {}
        for name in ("day", "hidden", "removed"):
            for item in now[name]:
                self.items[item["id"]] = item
                self.places.setdefault(item["id"], []).append(Place(name, item.get("reason")))

    def compare(self, expected: Asset) -> list[str]:
        first = self.first.get(expected.first())
        id = self._take(expected.path, first and first["id"])
        if id is None:
            return [f"`{expected.path}` has no asset"]
        found = [*self._placed(id, expected.place), *self._is(id, expected.of or expected.path),
                 *self._shows(id, expected)]
        if id in self.items:
            found += [*self._plays(id, expected), *self._pictured(id, expected)]
        found += self._marked(id)
        differences = [text.replace("{}", expected.path) for text in found]
        if expected.live and expected.live not in self.named:
            differences += self.compare(Asset(expected.live, NOWHERE))
        return differences

    def unnamed(self) -> list[str]:
        return [f"`{self.names[id]}` is an asset that no entry names" for id in self.left]

    def _take(self, name: str, wanted: str | None) -> str | None:
        """The asset at the path, the wanted one when several are; no other entry gets it."""
        there = [id for id in self.left if self.names[id] == name]
        id = wanted if wanted in there else next(iter(there), None)
        if id:
            self.left.remove(id)
        return id

    def _placed(self, id: str, place: Place) -> list[str]:
        places = self.places.get(id, [NOWHERE])
        return [] if places == [place] else [f"`{{}}` is {' and '.join(map(str, places))}, not {place}"]

    def _origin(self, id: str) -> str:
        return next((name for name, asset in self.first.items() if asset["id"] == id), NEW)

    def _is(self, id: str, wanted: str) -> list[str]:
        origin = self._origin(id)
        return [] if origin == wanted else [f"`{{}}` is {_identity(origin)}, not {_identity(wanted)}"]

    def _shows(self, id: str, expected: Asset) -> list[str]:
        own, wanted = expected.first(), expected.content()
        shown = next((name for name, asset in self.first.items() if asset["hash"] == self.assets[id]["hash"]), NEW)
        say = lambda name: "its own content" if name == own and name != NEW else _content(name)
        return [] if shown == wanted else [
            f"`{{}}` shows {say(shown)}, not {say(wanted)}"]

    def _plays(self, id: str, expected: Asset) -> list[str]:
        url = self.items[id].get("livePhotoVideoUrl")
        video = re.search(r"proxies/([^/]+)/", url)[1] if url else None
        name = video and self.names.get(video, video)
        if name != expected.live:
            return [f"`{{}}` is {_live(name)}, not {_live(expected.live)}"]
        return ["`{}`'s video is not served"] if url in self.unserved else []

    def _pictured(self, id: str, expected: Asset) -> list[str]:
        url = self.items[id]["proxies"]["thumbnail"]
        if url in self.unserved:
            return ["`{}`'s thumbnail is not served"]
        pictured = url is not None
        return [] if pictured == expected.thumbnail else [f"`{{}}` has {'a' if pictured else 'no'} thumbnail"]

    def _marked(self, id: str) -> list[str]:
        origin, asset = self._origin(id), self.assets[id]
        if origin == NEW:
            return []
        found = []
        if asset["starred"] != (origin in self.stars):
            found.append("`{}` is starred, which no command did" if asset["starred"] else "`{}` lost its star")
        if asset["hidden"] != (origin in self.hides):
            found.append("`{}` is hidden, which no command did" if asset["hidden"] else "`{}` is no longer hidden")
        return found


def _inside(folder: str, assets: list[dict]) -> list[tuple[str, dict]]:
    return [(asset["path"].removeprefix(f"{folder}/"), asset) for asset in assets
            if asset["path"].startswith(f"{folder}/")]


def _crawl(wanted: Counts | None, before: dict, now: dict) -> list[str]:
    found = []
    if wanted:
        swept = now["reconciliation"]
        for n, count, what in ((now["ingested"], wanted.ingested, "ingested"),
                               (swept["softDeleted"], wanted.soft_deleted, "soft-deleted"),
                               (swept["autoRestored"], wanted.restored, "restored")):
            if n != count:
                found.append(f"{n} {what}, not {count}")
        skipped = swept.get("skippedBecause")
        if skipped != wanted.skipped:
            say = lambda reason: f"skipped because of `{reason}`" if reason else "looked for"
            found.append(f"missing files {say(skipped)}, not {say(wanted.skipped)}")
        if not (now.get("duplicates") and before.get("duplicates")):
            found.append("no duplicate report")
        elif (copies := now["duplicates"]["copiesWithin"] - before["duplicates"]["copiesWithin"]) != wanted.copies:
            found.append(f"{copies} more copies, not {wanted.copies}")
    if now["failed"]:
        found.append(f"{now['failed']} failed, not 0")
    return [f"the crawl: {text}" for text in found]
