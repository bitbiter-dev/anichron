# Data model

The domain entities and the decisions behind their mapping. Code: `Anichron.Core/Domain/`, `Anichron.Core/Data/Configuration/`.

- **`docs/schema.sql` is the authority** on columns, types, indexes and delete behaviour. It is generated (`scripts/derive.sh schema`) and checked by CI. Never list columns here.
- **Why a column exists goes in `.HasComment(...)`**, next to its Fluent config, not in Markdown (ADR 0004).

## Entities

Fluent API only (`domain-has-no-data-annotations`), one `<Entity>Configuration` per entity in `Anichron.Core/Data/Configuration/`, found by `ApplyConfigurationsFromAssembly`. A relationship is configured by its dependent, the entity holding the foreign key. Columns are PascalCase. Table names can differ from entity names.

| Entity | What it is |
|---|---|
| `MediaAsset` | One file under a storage config: path, `ContentHash`, capture date (ADR 0015), the file's modified time, media type, soft-delete flag and `SoftDeleteReason`, `ArrivedAt` (`ingestion.md`), `PairedAssetId` (Live Photo → its MOV), `IsLivePhotoVideo` (ADR 0019) |
| `Metadata` | 1:1 with an asset: the owned `MediaDescription` (size, GPS, orientation, camera, duration) and the BlurHash |
| `ProxyFile` | One generated file per asset and `ProxyType` |
| `Burst` | Photos of one config taken moments apart; `PrimaryAssetId` is its earliest member; the cover a viewer sees (`GLOSSARY.md`) is chosen on read (`FlashbackReader`) |
| `BurstCheck` | One row per photo burst detection has checked |
| `AssetInteraction` | Per-user star, like, hide, views |
| `SeenDay` | A calendar date a user has seen (`GLOSSARY.md`), keyed by user and date; written by the API, never unset |
| `LibraryVisit` | When a user last opened a list of their library (`LibraryList`), keyed by user and list; written only by the API, through `ILibraryVisitWriter` (`only-api-writes-library-visits`) |
| `UserStorageConfig` | A user's storage root; `IsDisabled` hides its media and stops its work, `IsRemoving` marks a removal waiting on running work (`work-queue.md`, "Stopping a storage config") |
| `User`, `RefreshToken`, `Invite` | Identity; `User.SecurityStamp` follows ADR 0031; expired refresh tokens are deleted by the Worker's `TokenCleanup`; `ReplacedById` names the token a refresh rotated into, so a refresh recognises the token rotated last (ADR 0017); a per-user setting is a column on `Users`, carried on the profile; `User.Language` is any well-formed tag, and the UI owns the list of languages |
| `Glass` | Owned by `User`, optional: the user's glass blur and opacity, two nullable columns on `Users`; null follows the UI's default |
| `WorkItem` | One unit of Worker work (`work-queue.md`) |
| `ProxyOrphan` | A file a proxy sweep found with no `ProxyFile` row |
| `WorkerPresence` | A Worker, keyed by its claimant name, with whose configs it serves, its lease, the item it last gave up, and its proxy disk's free bytes while short of space (`work-queue.md`, "Presence") |
| `WorkScheduleInterval` | One periodic kind's interval in whole hours, for every storage config alike; a missing row is inserted by the `migrate` command (`DatabaseStartupExtensions.MigrateDatabaseAsync`) and read by both hosts (ADR 0023) |
| `SignInFailure` | Sign-in tries per typed name, each counted before its check, keyed by a hash of the normalised name, whether or not an account has it; written only by the API, through `ISignInFailures` (ADR 0025) |
| `IngestionFailure` | A file whose ingestion failed on its last attempted crawl, with its backoff; written only by the crawl, never read by the API (`ingestion.md`, "Failing files") |

## Decisions

- **Dedup is per storage config.** One *active* asset per `(StorageConfigId, ContentHash)`: a partial unique index, which is how a moved file finds its row again. The same bytes under two configs are two assets. A global unique `ContentHash` would break multi-user (`ModelInvariantsTests`).
- **One asset per path** within a config, soft-deleted rows included, so auto-restore finds a row at its path.
- **A soft-deleted row always has a `SoftDeleteReason` and an active row never does** (check constraint `CK_MediaAssets_SoftDeleteReason`).
- **`RootPath` is canonical, globally unique, strictly inside `/data/originals`, and never nests** in another config's root, in any letter case (`StoragePath.Canonicalize`, `Overlaps`).
  - The case rule holds on a case-insensitive mount, where `Mira` and `mira` are one folder. On a case-sensitive one it refuses two roots that differ only in case.
  - The nesting check is not atomic with the insert, so two writers at once can still add nested roots. Accepted: only an admin (`AdminStorageConfigService`) or the operator's start-up configuration (`WorkerInitializer`) writes a root.
- **`Month`/`Day` are columns** with a composite index, so On This Day is an index lookup rather than an `EXTRACT()` scan.
- **The soft-delete filter is the only global query filter.** It covers `MediaAsset` and everything hanging off it. Per-user rules (hidden, ownership) are query-level, because the Worker shares the context and has no user (`ModelInvariantsTests`).
- **Username and email are normalised by a value converter**, on writes and comparisons alike. The InMemory provider skips it for query parameters, so test reads through `ToQueryString()` on Npgsql.
- **NodaTime for every date and time** (`domain-uses-nodatime`). Convert a `DateTime` from `System.IO` at that boundary.
- **A `MediaDescription` instance belongs to one row.** EF tracks an owned value by its owner, so sharing one between rows loses values. `Unknown` returns a new value each time, and `AssetContent.Of` copies.
- **A Live Photo's video stores no size or duration:** its description is `MediaDescription.Unknown`. The API never publishes it on its own, and the player reads the duration from the `<video>` element.
- `Invite` carries the only concurrency token (`xmin`).
