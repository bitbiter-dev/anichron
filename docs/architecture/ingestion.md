# Ingestion

How the Worker turns files in storage into assets. Code: `Anichron.Worker/Crawling`, `Ingestion`, `Bursts`. The steps in one diagram: [worker-tasks.md](worker-tasks.md), "Inside a crawl".

A change here that depends on the files: the testbed case in `.claude/docs/design-process.md`, "What every issue carries".

## Crawl

- One `Crawl` work item per storage config, due the stored crawl interval after the last one finished (`work-queue.md`, "Scheduling").
- Walks folder by folder and never enters `CrawlExclusions` (dot-entries, NAS and OS system folders, app library packages) or the folder names in `Worker:ExcludedDirectories`.
- **Never follows a link.** Every link under the root is skipped at listing and counted as `skippedLinks`. A root that is, or sits under, a link fails the item.
- **Opens an original only through `IOriginalFiles`** (`Files/`, `worker-opens-originals-only-through-original-files`): it holds a file only when it is a regular file whose real path is exactly the root joined with its path. Every reader of an original takes the held file (`scripts/graph.sh affected IOriginalFiles`).
- The walk opens each media file once for its fingerprint; a refused one counts as a link. A file refused later fails with `RefusedOriginalException`.
- FFmpeg reads a video with its format's demuxer and only the `file` protocol (`MediaFormats`, `VideoInput`).
- An unreadable subfolder is logged and skipped, which makes the walk incomplete. An unreadable or missing root fails the item; when the Worker's uid is refused, the error names the root, the uid and the docs section.
- `MediaFormats` is the one list of accepted formats, by extension. A format joins it only with a real fixture the decoder and MetadataExtractor read (`MediaFormatsTests`, the guard).
- A file it finds no type for (an `.AAE` sidecar, a `.txt`) is logged at `Debug` and counted (`work-queue.md`, "Crawl result").
- Files flow through a bounded `Channel<T>` to `Worker:MaxConcurrentFiles` consumers. Processing is idempotent.
- A file whose bytes a decoder rejects (`BrokenFile`) logs one `Warning` with the reason and no stack trace; metadata extraction logs it only at `Debug`. It counts in `failed` at once.
- Any other failure logs at `Debug` and the item runs once more after the walk, through the same consumers. Only a second failure counts in `failed`, logged at `Error` with its exception.
- An item whose proxies do not fit waits for space ("Proxy space"): it counts in `waitingForSpace`, neither processed nor failed, and is not tried again in the crawl.

### Failing files

`IngestionFailureLedger` is the one home of the fingerprint and the backoff. Its rows (`IngestionFailure`) are keyed by config and primary path.

- **Load:** the crawl loads the config's rows once. The walk skips an item whose row is not due (`RetryAfter`) and whose fingerprint as the walk read it (`FileFingerprint`) still matches. A skip logs a `Warning` and counts in `skippedFailing`, not `found`; its paths still go into `FoundPaths`.
- **Record:** after `MissingFileSweep`, in one save. A failed item's row counts one more failure on the same fingerprint, or starts again at 1. A succeeded item's row goes. A waiting item's row stays as it was, and a waiting item gets none.
- **Prune:** only when the sweep ran and the walk reached something, rows whose path is no item's primary path go. A cancelled crawl writes nothing.
- **Backoff:** `IngestionFailureLedger.Backoff`, scaled by the stored crawl interval and relative to the crawl's finish, so the first failure retries at the next crawl.

## One item, step by step

An item is one file, or both halves of a Live Photo.

1. **Hash** the content (XXHash64).
2. **Classify.** `IngestionClassifier` loads every relevant row in one query (`FindByHashesOrPathsAsync`) and gives each half a `FileOutcome`, the `Stored` row it acts on, the `Retired` row it soft-deletes, and a `PairingAction`. Nothing else asks the database whether content is known.
3. **Process new content** (`New`, `ContentChanged`, `AutoRestoredContentChanged`): metadata, admission to the proxy space (`ProxySpaceMiddleware`), proxies, then the `IOutcomeWriter` for that outcome. Every other outcome stops after `LivePhotoPairer` and `KnownFileReconciler`.
4. **Save once.** Steps only stage changes; `IngestionSaver.TrySaveItemAsync` commits the item in one save, so an item is atomic and a failed one is redone whole: after the walk, then by a later crawl ("Failing files"). A lost uniqueness race (`LostIngestionRace`) skips the item until the next crawl.

One home per rule: a row takes new content only through `StoredContent.TakeAsync`, is auto-restored only through `ReactivateAsync` (which clears its reason), and is retired only through `RetireAsync`.

A row is marked seen only through `SeenInStorage.Stamp` (`only-seen-in-storage-stamps-seen`): it puts the row at the file's path and sets `LastSeenInStorage` and `FileModifiedAt`, that file's modified time, in one step, so a touched, moved or edited file moves in the Undated section at the next crawl.

A row is stamped as arrived (`GLOSSARY.md`, "Arrival") only through `Arrival` (`only-arrival-stamps-arrived`). Writers stage the row on the item (`IngestionContext.StageArrival`); `IngestionSaver` stamps the staged rows just before the item's save, after any transcode, so a visit meanwhile never hides it. The bulk `SoftDeleteAsync` sets `ArrivedAt` in its own update, from an `ArrivalStamp`, which only `Arrival.Now` makes.

`RetireAsync` records why: `Overwritten` for a path another file took, `Missing` for the row a move left, `Superseded` for a video its photo lets go of. A photo's video goes with the photo's reason, and `IngestionSaver` soft-deletes retired-first rows grouped by reason.

**Adding an outcome:** a classifier branch, a `FileOutcome` value and its handler or writer. Its writes go into the item's one save.

## Reconciliation

For a file with content H at path P, first match wins (ADR 0011 for the path-holder rule):

| Situation | Outcome |
|---|---|
| A video alone that matches a row with `IsLivePhotoVideo` set | `LoneLivePhotoVideo`: the video row is left alone (it follows its photo) |
| An active row holds H at P | `Unchanged` |
| An active row holds H at Q, Q still exists, an active row at P | `OverwrittenByCopy`: P's row is soft-deleted |
| … Q still exists, no active row at P | `DuplicateCopy`, reported |
| … Q gone, a row at P | `OverwrittenByMove`: P's row takes Q's content, Q's row is soft-deleted, in one transaction |
| … Q gone, no row at P | `Moved` |
| No active row holds H, an active row at P | `ContentChanged`: edited in place |
| A soft-deleted row at P | `AutoRestored`, or `AutoRestoredContentChanged` |
| A soft-deleted row holds H | `AutoRestoredMoved` (the most recently seen one) |
| Otherwise | `New` |

- A row that takes content keeps its `Id`, interactions and `PairedAssetId`; its burst check is cleared.
- An edit keeps the stored capture date unless the new content records its own.
- Auto-restore leaves interactions alone, so a hidden asset stays hidden.
- After the walk, `MissingFileSweep` soft-deletes, as `Missing`, the active rows whose path was not found, plus the video of every missing Live Photo. It does nothing when the walk was incomplete (`IncompleteWalk`) or found no media while rows exist (`EmptyRoot`).
- Swapping the contents of two paths can soft-delete both rows for one crawl; the next crawl restores them.

## Live Photos

- **Which files pair:** a photo whose format's `LivePhotoRole` is `Photo` and a `Video` file of the same name in the same folder (`MediaFormats`). Of names that differ only in case or in the photo's format, `LivePhotoLinker.Pair` gives each video to one photo; the others are files of their own.
- **One unit.** The photo is classified first. The MOV half then runs the same table against the photo's paired row, unless another row holds the MOV's path: the path holder wins and the photo is re-pointed to it.
- **A video has one photo, and a soft-deleted photo never points at an active video.** Pairing goes only through `PairedMovResolver.PairAsync`; a unique index on `PairedAssetId` backs it. Retiring a photo retires its video.
- **A video a photo lets go of is retired.** When `PairAsync` points a photo at another video, it soft-deletes the previous one through `StoredContent.RetireAsync`, unless the item's MOV half already retires it. Pairing sets `IsLivePhotoVideo`, which is never cleared, so the let-go video never comes back as a memory of its own (ADR 0019).
- The paired MOV is its own asset and owns its `WebVideo`, which `PairedMovProxyWriter` writes when the MOV takes content or still lacks one.
- The video takes its photo's whole capture date, in one place: `PairedMovResolver.DateFromPhoto`.

## Metadata

- `MediaMetadata` reads every file's metadata, for burst detection too. Which fields: ADR 0016.
- `MetadataExtractionMiddleware.Extract` is pure. One reader per part in `Ingestion/Extraction`: `RecordedDates`, `Positions`, `Frames`, `Durations`.
- Capture date and time zone: ADR 0015. An undated file gets its proxies, but never appears in On This Day or a burst. Its modified time never becomes a capture date.
- The time zone is looked up from the GPS position (`CaptureZones`). `TZ` must be the same on the API and every Worker.
- A video's Apple creation date is MetadataExtractor's `TagCreationDate` (`RecordedDates`).
- Orientation comes from where the pixels are actually turned: HEIF `irot` and `imir` in the order the primary item's `ipma` lists them (`HeifPrimaryItem`), a video's track rotation, otherwise EXIF. `Metadata.Orientation` applies only when serving an original image; a proxy is never rotated by it.
- A HEIF's stored size is its `ispe` cropped by any `clap`, as libheif crops it (`HeifCleanAperture`), so it is the size the decoder outputs.

## Proxies

- `Thumbnail`, `FullPreview` and `WebVideo` are files made at ingestion; the BlurHash is a string in `Metadata.Blurhash`.
- **`CompactPreview` is made after ingestion**, by its own work kind (`CompactPreviewHandler`): a JPEG XL from the asset's `FullPreview` file, a chunk per item, enqueued after a crawl that ingested anything and periodically. A failure is skipped until the next periodic pass. A content change drops its row (`ProxyFileRows.Replace`), so the next pass makes a new one.
- A photo's come from the photo. A standalone video gets its `WebVideo` and a poster (thumbnail, preview, BlurHash) from its frame at 1 s. A Live Photo's video gets only its `WebVideo`.
- `IUprightImageSource` supplies the `UprightImage` once: a photo, or a video's frame, through `IUprightImageDecoder`. `MagickImageDecoder` reads only the formats its byte allow-list names (ADR 0016); anything else, or a picture over its budgets, is `UnreadableImageException`. Magick only warns on a cut file, so a checkable one fails before decoding (`ImageCompleteness`). It is shrunk largest-first; each generator gets its own copy.
- Decodes share a memory allowance, reserved in the decoder (`PictureMemory`, ADR 0016). `ImageProxyMiddleware` disposes the picture before the next step, so no transcode or save holds a reservation.
- The middleware passes every step's bound to the decoder, so a JPEG decodes at the smallest libjpeg scale that covers them all (ADR 0016).
- Sizes are edge-based and never upscale. The video encoder is picked at runtime, in `VideoCodec`'s order: hardware first, then software.
- **Every `WebVideo` and video poster is SDR BT.709.** `ffprobe` reads the source's colour, and `VideoColour.Bt709Filter` holds the rule: HDR is tone-mapped, other tagged colour (a Live Photo's Display P3) is converted, BT.709 or untagged passes as is. The Dolby Vision RPU is dropped, and so is the source's metadata (ADR 0016).
- A codec (`VideoCodec`) carries its encoder order, pixel format, profile and colour tags; its encoder probe encodes with them.
- A changed `Worker:VideoShortEdge` or `Worker:CompactPreviewLongEdge` does not resize existing proxies. The files, `video.mp4` and `compact-preview.jxl`, name no size.
- Proxy paths derive from content (CLAUDE.md, "Storage Layout").

### Proxy space

The proxy disk is short of space when it has no more free than `Worker:ProxyReserveGigabytes` (`GLOSSARY.md`, "Reserve"). `ProxyDiskSpace.Fits` is the one home of that rule, which `IsShort` asks; `ProxyDisk.Measure` reads the figures. Each Worker reports a short disk with its presence beat (`work-queue.md`, "Presence").

- **Admission:** a work item's `ProxySpace` admits each file before its proxies are made and holds its estimate until the file finishes. A file that does not fit beside what is held throws `WaitingForSpaceException`.
- **Where:** `ProxySpaceMiddleware` admits a processed item's files before the first decode; `PairedMovProxyWriter` admits a Live Photo's video before it transcodes. An item that makes no proxy never asks.
- **Estimate** (`ProxyAdmission`): a photo is 0; a video is its length at the video and audio proxy bitrates, or its original's size when its length is unknown.
- **A real no-space or quota error** (`NoSpace.Is`, from a file write or ffmpeg) counts the same, and latches the work item's space short, so every later file waits.
- **Compact previews** check before each asset that the disk is not short of space. The first that waits ends the chunk: no next chunk is queued, and the next periodic pass tries again.
- Each handler logs one `Warning` per work item with waiting files.

## Failure ownership

- `ProxyStagingWriter` is the only place a proxy reaches its final name: its caller writes a per-attempt `.tmp`, and it renames it, then registers the proxy on the item. `ArchitectureRules.MayWriteByPath` lists the types that may write a file by path (`proxies-reach-final-name-only-in-staging-writer`).
- When a step fails, waiting for space included, `IngestionPipelineRunner` deletes only the proxies this attempt created and its temporary files. It removes a directory only when it is empty, never recursively, because other rows and attempts share content-derived paths.
- On a lost race, the item releases the MOV proxies it staged, because the winner owns them.
- A clean shutdown drops the in-flight temporary file, keeps completed proxies and re-throws the cancellation.
- Not reclaimable in-process: a hard kill, a storage config's cascade delete, and the old directory of a file edited in place. A proxy sweep reclaims them (`work-queue.md`, "Proxy sweeps").

## Bursts

ADR 0009 for the matcher.

- A `BurstDetection` work item per config, enqueued when its crawl finishes and scheduled as a fallback.
- A Live Photo never joins a burst: a photo paired with an active video is never checked, never a candidate and never a neighbour (`EfBurstRepository.NotLive`).
  - Live here means paired with an active video, playable or not. The API shows a pair as Live only once its video has a `WebVideo` proxy (`AssetDtoMapper`), so a pair whose video failed to transcode shows as a still and still never joins a burst.
- It first repairs: every Live member leaves its burst and loses its check, then a burst with fewer than 2 active members is deleted; otherwise its earliest active member becomes the cover.
- Then it checks each unchecked non-Live photo whose capture date has a time of day (`CaptureSources.Timed`), oldest first, and records a `BurstCheck`. A content change clears the check.
- A photo joins a burst when it has the same Apple `BurstUUID` as another, at any time, or when a photo of the same camera within `Worker:BurstGapSeconds` scores at least `Worker:BurstSimilarityThreshold`, unless the burst would then span more than `Worker:BurstSpanSeconds`. Bursts merge into the oldest.

## Duplicates

Reported, never merged. `SharedContentReporter` logs the copies within a config and across the same user's configs at the end of each crawl. Duplicates across users are expected and never reported.
