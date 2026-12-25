# Media reads

How the API reads a user's assets. Code: `Anichron.Core/Data/Repository/AssetViewReader.cs`, `FlashbackReader.cs`, `SoftDeletedAssetReader.cs`, `MediaAssetVisibility.cs`, `Anichron.API`.

## Asset lists

- **Every list of visible assets goes through `IAssetViewReader`**, in one SQL statement projected into an `AssetView`. No API type touches a media entity (`api-reads-media-through-views`).
- Every view carries its media as an `AssetMedia`, projected only by `AssetMedia.Into`. A new media field or proxy type goes there.
- Ownership is `OwnedBy` (owner, enabled config). `VisibleTo` is `OwnedBy` plus active; `SoftDeletedFor` is `OwnedBy` plus soft-deleted. Both hold under `IgnoreQueryFilters()`.
- The one read outside them is an admin's count of photos and videos, per user (`IUserRepository.CountAssetsAsync`) or per config (`IUserStorageConfigRepository.ListWithOwnersAsync`): both read `CountedForAdmin`, every row, a number and nothing else: **the admin role reads no media** (ADR 0033).
- Each selection declares the set it reads: **shown** (`NotHiddenFor`) or **hidden** (`HiddenFor`). The reader applies `VisibleTo` and that set's rule for the caller, and leaves out:
  - a Live Photo's paired MOV, which reaches the client only as the photo's `PairedMovId`;
  - undated assets, unless the selection lists them (`ListsUndated`). `HiddenAssets` and `UndatedAssets` do; flashbacks and bursts never do.
  - A dated list's asset is an `AssetDto`, its date required. A listed asset is a `ListedAssetDto`, without a date: Hidden's item carries an optional `taken`, and Undated's none.
- **A new list view is a new `IAssetSelection`** (e.g. `AssetsById`, `BurstMembers`, `HiddenAssets`, `UndatedAssets`): its set, its filter on entity columns (`Apply`), and optionally its order and page over the joined rows (`Page`). A new list adds no reader method; `CountAsync` counts a selection without its page, and `AnyAsync` answers whether it has any.
- Grouping and ordering happen in memory, except for the keyset lists, which order newest first, then by id, and page by keyset on that pair in SQL (`KeysetCursor`, encoded by `KeysetCursors`): `HiddenAssets` by `HiddenAt`, `UndatedAssets` (the shown undated assets) by `FileModifiedAt`.
  - Each is an `IKeysetSelection`, whose `CursorOf` continues it from its own sort key. `ReadPageAsync` reads a page of one, with `total`, the count of the whole list.
- **A keyset page is read by `KeysetPage.ReadAsync`** in Core: one row more than the page, and the next cursor from its last row. Endpoints only format it.
- The published `mediaType` is `LivePhoto` only when the paired video is visible and has a `WebVideo`; otherwise `Image` (`AssetDtoMapper`, for every view through its `AssetMedia`).

## Flashbacks

- **`IFlashbackReader`**, separate from `IAssetViewReader` but on the same base (`EfAssetViewReader.Listed`), reads narrow keys first (`FlashbackItem`), then full views only for the memories it returns (`AssetsById`).
- A burst is one key: its cover, chosen in SQL over all its shown members, found by burst id, with the burst's starred and liked state and count.
- On This Day's rule is one predicate, `OnThisDay.Includes`: the same month and day in an earlier year. For 28 February it also matches 29 February in years without one; 29 February matches only itself.
- A day's memories run years newest first, then starred first, by capture time and id. A recent day shows the first of them.
- `GET /api/v1/flashbacks/days` (`ReadRecentDaysAsync`): SQL narrows the keys to the window's day ranges (`DayWindow.Covering`). `WalkAsync` reads the days just before `before` first, the rest of the year only when those are short, and takes each date's first key by `Includes` and the day's order.
- Both the day and the recent days carry `Seen`, the caller's own (`FlashbackReader`). `PUT /api/v1/flashbacks/days/{date}/seen` marks a day through `ISeenDayWriter`, within the window `FlashbackEndpoints` derives from the recent days' reach.

## Soft-deleted assets

- **`ISoftDeletedAssetReader`**, separate from `IAssetViewReader`, so no selection can widen `VisibleTo`. It reads `SoftDeletedFor` and leaves out any row another of the owner's rows points at through `PairedAssetId`, whatever that row's status: a Live Photo's video folds into its photo, a video whose photo is active is left out, and a superseded video is an item of its own.
- Hidden and undated assets are listed, and bursts are not collapsed.
- `GET /api/v1/assets/soft-deleted` pages it newest `LastSeenInStorage` first, then id, by keyset in SQL (`KeysetCursor`). Each item carries the media fields, the path, `lastSeenInStorage` and `reason`, and no interaction state. Every page also carries `total`, the count of the whole list.
- `POST /api/v1/assets/purges` accepts the requested ids the list holds, plus each accepted Live Photo's soft-deleted video (`ResolvePurgeAsync`). Any other id is left out without a trace. It enqueues one `AssetPurge` per storage config, and nothing when nothing is accepted. Its `DedupKey` hashes that config's asset ids, so the same purge posted again while queued coalesces (`work-queue.md`, "Purges").

## The library

- `GET /api/v1/library` (`ILibraryReader`) gives Settings each list's `total`, its first covers in its own order (at most `MostCovers`, the document's `maxItems`) and `new`: Hidden through `HiddenAssets`, Undated through `UndatedAssets`, Removed through `ISoftDeletedAssetReader`.
- **New** is an arrival after the caller's last visit of that list (`LibraryVisits`), or any item when never visited (`ArrivedAfter`): Undated's through `UndatedArrivals`, the shown set; Removed's through `AnyArrivedAsync`, the folded set. Hidden is never new.
- `PUT /api/v1/library/{list}/visit` (`LibraryList`'s names in kebab case, the document's `LibraryList`; any other is `404`) stamps the server's now through `ILibraryVisitWriter`. The list page sends it after its first page arrives.

## Proxy URLs

- A row keeps its `Id` when its content changes, so every proxy URL carries the content hash: `proxies/{assetId}/{type}?v={hash}` (`ProxyKinds.UrlOf`).
- Only a request whose `v` is the current hash is cached `immutable`. A stale or missing `v` gets the current file with `no-cache`, never a `404`.
- `compactPreview` is null until the Worker has made one. The client shows it instead of `preview` only on a small screen that decodes JPEG XL, decided once per session (`api/display.ts`), and maps it into `preview` in `memoryOf` (`api/memories.ts`), so prefetch and every screen read one URL.
- The proxy route serves an asset the caller owns, soft-deleted included (`FindOwnedProxyAsync`); anyone else gets `404`.
- The proxy route also accepts the `__Secure-media_token` cookie (ADR 0013). `ProxyEndpoints` owns that scheme, privately, so no other route can accept the cookie.

## Interaction rules

`AssetInteraction` is per user:

- **hidden:** `HiddenAt` is set; every hide stamps it anew and an unhide clears it. Left out of that user's shown set at query level, not a global filter, and listed by `GET /api/v1/assets/hidden`, each asset alone (no burst).
- `PATCH /api/v1/assets/interactions` hides or unhides up to `MaxInteractedAssets` ids in one save (`SetHiddenAsync`), one `HiddenAt` for the batch, and answers with the ids it applied. Ids not visible to the caller are left out without a trace. An unhide creates no row.
- Every write, one asset or a batch, runs in one transaction that first locks the caller's user row, then the caller's configs holding the assets (`EfInteractionTransaction`, the lock order in `work-queue.md`). A write that waits on the user's deletion or a config's removal then finds the asset gone and answers `404`; a batch skips it.
- **starred:** always included, and sorted first within its year.
- **liked:** `DisplayWeight` 2.0 instead of 1.0. It is computed by `FlashbackWeight.For`, never stored.
