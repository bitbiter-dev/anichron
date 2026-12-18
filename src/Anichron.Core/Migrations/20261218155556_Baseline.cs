using System;
using Microsoft.EntityFrameworkCore.Migrations;
using NodaTime;

#nullable disable

namespace Anichron.Core.Migrations;

/// <inheritdoc />
public partial class Baseline : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SignInFailures",
            columns: table => new
            {
                NameHash = table.Column<byte[]>(type: "bytea", nullable: false, comment: "SHA-256 of the typed name, normalised as sign-in matches it: a fixed-length key whatever was typed, never the name in clear."),
                Failures = table.Column<int>(type: "integer", nullable: false, comment: "Wrong tries since the count last started; at SignInTries.Allowed the name is in a cooldown."),
                ExpiresAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false, comment: "When the count starts again: the idle window after the last wrong try, or the cooldown's end.")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SignInFailures", x => x.NameHash);
            },
            comment: "Wrong sign-in tries per typed name, whether or not an account has that name. Written only by the API, outside SaveChanges; a row is deleted once expired, on success and on a password reset.");

        migrationBuilder.CreateTable(
            name: "Users",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Username = table.Column<string>(type: "text", nullable: false, comment: "Always stored trimmed and lowercased: an EF value converter applies IdentityNormalizer.Normalize on every write and to every equality comparison against this column, so the case-sensitive unique index cannot hold two spellings of one name."),
                Email = table.Column<string>(type: "text", nullable: false, comment: "Always stored trimmed and lowercased: an EF value converter applies IdentityNormalizer.Normalize on every write and to every equality comparison against this column, so the case-sensitive unique index cannot hold two spellings of one name."),
                PasswordHash = table.Column<string>(type: "text", nullable: false, comment: "Argon2id. The parameters live with the hasher, not here, so rotating them does not require a migration."),
                IsAdmin = table.Column<bool>(type: "boolean", nullable: false),
                IsDisabled = table.Column<bool>(type: "boolean", nullable: false),
                MustChangePassword = table.Column<bool>(type: "boolean", nullable: false, comment: "Set with every temporary password. Every protected route then answers 403 except the handful needed to change it."),
                StoryOpeningEnabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true, comment: "Whether a story tapped on Home pops out of its thumbnail and shrinks back into it; off, it fades. The UI also fades under reduced motion."),
                StoryReactionsEnabled = table.Column<bool>(type: "boolean", nullable: false, defaultValue: true, comment: "Whether starring, liking and hiding a memory play their flourishes, and hide waits for its own; off, only the colour changes and hide acts at once. The UI also skips them under reduced motion."),
                StoryYearChangeEnabled = table.Column<bool>(type: "boolean", nullable: false, comment: "Whether the story pushes the next year group in when it moves to another year; off, it cuts. The UI also cuts under reduced motion."),
                Language = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true, comment: "A language tag, checked only for shape. Null follows the browser. The UI owns the list of languages and treats a tag it cannot show as null."),
                Glass_Blur = table.Column<int>(type: "integer", nullable: true, comment: "The backdrop blur of the UI's glass, in px. Null in both Glass columns follows the UI's default."),
                Glass_Opacity = table.Column<decimal>(type: "numeric(3,2)", nullable: true, comment: "The opacity of the UI's glass surfaces. Null in both Glass columns follows the UI's default.")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Users", x => x.Id);
            },
            comment: "Owns storage configs and interactions. All identity writes happen in the API; the Worker only reads.");

        migrationBuilder.CreateTable(
            name: "WorkScheduleIntervals",
            columns: table => new
            {
                Kind = table.Column<string>(type: "text", nullable: false, comment: "WorkKind, persisted as text, as in WorkItems.Kind."),
                IntervalHours = table.Column<int>(type: "integer", nullable: false, comment: "Whole hours from a schedule's last finish until it is due again. No schedule can be switched off.")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WorkScheduleIntervals", x => x.Kind);
                table.CheckConstraint("CK_WorkScheduleIntervals_IntervalHours", "\"IntervalHours\" BETWEEN 1 AND 743");
            },
            comment: "How often each periodic kind runs, one row per kind for every storage config alike. The migrate command inserts a missing row with the kind's default and keeps a stored one; only the API changes an interval, and every Worker reads them at each scheduler tick.");

        migrationBuilder.CreateTable(
            name: "Invites",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                TokenHash = table.Column<string>(type: "character varying(44)", maxLength: 44, nullable: false, comment: "Hash, never the token itself. 44 chars — base64 of a 32-byte value."),
                CreatedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                ExpiresAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                UsedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: true),
                CreatedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                UsedByUserId = table.Column<Guid>(type: "uuid", nullable: true),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Invites", x => x.Id);
                table.ForeignKey(
                    name: "FK_Invites_Users_CreatedByUserId",
                    column: x => x.CreatedByUserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_Invites_Users_UsedByUserId",
                    column: x => x.UsedByUserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            },
            comment: "Admin-issued registration tokens. Registration requires one; the first user (bootstrap admin) is exempt. Redemption is a read-then-write race, which is why this is the only table carrying a concurrency token.");

        migrationBuilder.CreateTable(
            name: "LibraryVisits",
            columns: table => new
            {
                UserId = table.Column<Guid>(type: "uuid", nullable: false, comment: "The user who opened the list; a visit is never shared between users."),
                List = table.Column<string>(type: "text", nullable: false, comment: "The list opened, a LibraryList name."),
                VisitedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false, comment: "When the user last opened the list; each opening moves it to the server's now.")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_LibraryVisits", x => new { x.UserId, x.List });
                table.ForeignKey(
                    name: "FK_LibraryVisits_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            },
            comment: "When the user last opened a list of their library. Settings badges the list when a row arrived after it (MediaAssets.ArrivedAt). Written by the API; deleted with the user.");

        migrationBuilder.CreateTable(
            name: "RefreshTokens",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                TokenHash = table.Column<string>(type: "text", nullable: false, comment: "Hash, never the token itself — a database disclosure must not hand out usable sessions."),
                CreatedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                ExpiresAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                RevokedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: true),
                ReplacedById = table.Column<Guid>(type: "uuid", nullable: true, comment: "The token this one was rotated into. Presenting this token shortly after RevokedAt, while that one is still active, is a lost refresh response, not theft: the successor is rotated in its place (ADR 0017 sets the window).")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RefreshTokens", x => x.Id);
                table.ForeignKey(
                    name: "FK_RefreshTokens_RefreshTokens_ReplacedById",
                    column: x => x.ReplacedById,
                    principalTable: "RefreshTokens",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_RefreshTokens_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            },
            comment: "Issued and revoked by the API; expired rows are swept by the Worker's TokenCleanup work item. One of the few tables both services touch.");

        migrationBuilder.CreateTable(
            name: "SeenDays",
            columns: table => new
            {
                UserId = table.Column<Guid>(type: "uuid", nullable: false, comment: "The user who saw the day; seen is never shared between users."),
                Date = table.Column<LocalDate>(type: "date", nullable: false, comment: "The day seen, the year included: the same day and month next year starts unseen."),
                SeenAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false, comment: "When the story first reached the day's last memory; a later watch keeps it.")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SeenDays", x => new { x.UserId, x.Date });
                table.ForeignKey(
                    name: "FK_SeenDays_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            },
            comment: "A calendar date whose On This Day the user played as a story up to its last memory. Written by the API when the story reaches that memory, never unset or pruned; deleted with the user.");

        migrationBuilder.CreateTable(
            name: "StorageConfigs",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                RootPath = table.Column<string>(type: "text", nullable: false, comment: "GLOBALLY unique, not per user: a path cannot be assigned to two configs across all users. Two users indexing the same directory would duplicate every asset and let one user's config removal cascade away the other's rows."),
                IsDisabled = table.Column<bool>(type: "boolean", nullable: false, comment: "Switched off by an admin: its assets show to no one, it is not crawled and no work is queued for it, but every row is kept until it is enabled again."),
                IsRemoving = table.Column<bool>(type: "boolean", nullable: false, comment: "An admin removed it while its work was running. The row is deleted, cascading, once no item of it runs.")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_StorageConfigs", x => x.Id);
                table.CheckConstraint("CK_StorageConfigs_RemovingIsDisabled", "NOT \"IsRemoving\" OR \"IsDisabled\"");
                table.ForeignKey(
                    name: "FK_StorageConfigs_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            },
            comment: "A storage root assigned to one user. This is the boundary that scopes assets to a user and lets several Workers each monitor a separate config.");

        migrationBuilder.CreateTable(
            name: "WorkerPresences",
            columns: table => new
            {
                Name = table.Column<string>(type: "text", nullable: false, comment: "The Worker's claimant name, as in WorkItems.ClaimedBy: its user, or * for every user, at its host."),
                UserId = table.Column<Guid>(type: "uuid", nullable: true, comment: "The user whose storage configs the Worker serves; null for every user's. Deleting the user deletes the row: the Worker's beats then fail, it still claims unscoped items until it stops, and it refuses to start again."),
                LastSeenAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false, comment: "The Worker's last beat, or its graceful stop."),
                ExpiresAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false, comment: "The Worker counts as running until then: a lease past its last beat, or its graceful stop."),
                AbandonedKind = table.Column<string>(type: "text", nullable: true, comment: "WorkKind, as text, of the item the Worker stopped for at LastSeenAt because the item did not stop within the cancel grace; null otherwise. A snapshot, so it outlives the item. The next beat clears it."),
                AbandonedOwnerName = table.Column<string>(type: "text", nullable: true, comment: "The username owning that item's storage config, a snapshot taken at the stop; null for an unscoped item or none. The next beat clears it.")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WorkerPresences", x => x.Name);
                table.ForeignKey(
                    name: "FK_WorkerPresences_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            },
            comment: "A Worker and the users it serves, refreshed on every poll. Written only by the Worker; the API reads it. WorkItemRetention deletes a row expired for longer than the retention.");

        migrationBuilder.CreateTable(
            name: "IngestionFailures",
            columns: table => new
            {
                StorageConfigId = table.Column<Guid>(type: "uuid", nullable: false),
                FilePath = table.Column<string>(type: "text", nullable: false, comment: "The item's primary path relative to the storage config root, as MediaAssets.FilePath: a Live Photo's photo."),
                Fingerprint = table.Column<string>(type: "text", nullable: false, comment: "Length and last-write time of each of the item's files, taken before the failed attempt read them. A crawl that sees another fingerprint tries the file at once."),
                Failures = table.Column<int>(type: "integer", nullable: false, comment: "Consecutive crawls whose attempt failed on this fingerprint; a changed fingerprint starts again at 1."),
                Reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false, comment: "The last failure's exception type and message, truncated."),
                FirstFailedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                LastFailedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                RetryAfter = table.Column<Instant>(type: "timestamp with time zone", nullable: false, comment: "A crawl before this time skips the file while its fingerprint holds. The delay doubles with each failure, up to Worker:IngestionRetryMaxDays.")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_IngestionFailures", x => new { x.StorageConfigId, x.FilePath });
                table.ForeignKey(
                    name: "FK_IngestionFailures_StorageConfigs_StorageConfigId",
                    column: x => x.StorageConfigId,
                    principalTable: "StorageConfigs",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            },
            comment: "A file of a storage config whose ingestion failed on its last attempted crawl. Written only by the Worker's crawl, once per crawl: a success or a complete walk that no longer finds the file deletes the row. The API never reads it, since its paths are media data.");

        migrationBuilder.CreateTable(
            name: "WorkItems",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                Kind = table.Column<string>(type: "text", nullable: false, comment: "WorkKind, persisted as text. Picks the payload type and the handler through the registry, never through a switch."),
                Payload = table.Column<string>(type: "jsonb", nullable: false, comment: "The kind's IWorkPayload, serialised with System.Text.Json and NodaTime settings."),
                DedupKey = table.Column<string>(type: "text", nullable: true, comment: "Opt-in coalescing. While an item with this key is Queued, enqueueing the same key returns that item instead of adding a second; the partial unique index enforces it."),
                StorageConfigId = table.Column<Guid>(type: "uuid", nullable: true, comment: "The storage config the work belongs to, or null for unscoped work. A per-user Worker claims only its user's configs and unscoped work; deleting the config deletes its items. At most one item per config is Running, across all Workers, so two attempts never touch one config's files at once: the claim passes over a busy config, and a partial unique index rejects a racing second claim."),
                RequestedBy = table.Column<Guid>(type: "uuid", nullable: true, comment: "The user who asked for the work: an admin, or the owner of the assets a purge forgets; null when a Worker's scheduler enqueued it."),
                RequestedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                Status = table.Column<string>(type: "text", nullable: false, comment: "Queued, Running, Succeeded, Failed or Cancelled, persisted as text."),
                Attempt = table.Column<int>(type: "integer", nullable: false, comment: "Incremented by every claim. Every write a Worker makes while running an item is fenced by (Id, Attempt), so an attempt that lost its lease changes nothing."),
                Stalls = table.Column<int>(type: "integer", nullable: false, comment: "Lease expiries, counted by lease recovery. A graceful shutdown hands the item back without counting one; the item fails as stalled once the limit is reached."),
                ClaimedBy = table.Column<string>(type: "text", nullable: true, comment: "The claiming Worker's name from WorkerName.Of: its user, or * for every user, at its host. Matches WorkerPresences.Name, which names the Worker's current item."),
                StartedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: true),
                LeaseUntil = table.Column<Instant>(type: "timestamp with time zone", nullable: true, comment: "Extended by every heartbeat. A Running item past it belongs to a dead or paused Worker and goes back to the queue."),
                FinishedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: true),
                UpdatedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false, comment: "Moves on every insert, claim and transition, and on a heartbeat only when the progress snapshot changed, so a reader can ask what changed since a point in time."),
                CancelRequestedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: true, comment: "When an admin asked to cancel the item. A Queued item is cancelled at once; a Running one keeps running until the Worker's next heartbeat reads this and cancels its handler. A requested item is never queued again: release and lease recovery end it Cancelled. A cancelled periodic item counts as that run, so the next one follows a full interval later."),
                ProgressDone = table.Column<long>(type: "bigint", nullable: false),
                ProgressTotal = table.Column<long>(type: "bigint", nullable: true, comment: "With ProgressDone, the latest progress snapshot (done, optional total), overwritten by each heartbeat; no history is kept."),
                Result = table.Column<string>(type: "jsonb", nullable: true, comment: "The handler's results summary, written when the item succeeds, or when it is cancelled after its handler returned one; a Cancelled item's results are partial."),
                Error = table.Column<string>(type: "text", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WorkItems", x => x.Id);
                table.ForeignKey(
                    name: "FK_WorkItems_StorageConfigs_StorageConfigId",
                    column: x => x.StorageConfigId,
                    principalTable: "StorageConfigs",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_WorkItems_Users_RequestedBy",
                    column: x => x.RequestedBy,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
            },
            comment: "Durable work for the Worker, scheduled by Workers or requested by an admin. Only IWorkQueue inserts rows; the API's only other write is an admin's cancel, and every other state change belongs to the Worker's executor. Delivery is at least once, so handlers start from scratch and converge.");

        migrationBuilder.CreateTable(
            name: "ProxyOrphans",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                SweepId = table.Column<Guid>(type: "uuid", nullable: false, comment: "The ProxySweep work item that found the file; retention of the item purges its report."),
                ProxyPath = table.Column<string>(type: "text", nullable: false, comment: "Path relative to the proxy root, compared as is with ProxyFiles.ProxyPath."),
                StorageConfigId = table.Column<Guid>(type: "uuid", nullable: true, comment: "The storage config named by the file's directory, read through IProxyDirectoryStrategy; null when the path names none. No foreign key: the config may be gone already, or go later."),
                SizeBytes = table.Column<long>(type: "bigint", nullable: false, comment: "Size at the scan. A deletion skips the file when its size has changed since."),
                LastWriteTime = table.Column<Instant>(type: "timestamp with time zone", nullable: false, comment: "Last write time at the scan, truncated to microseconds. A deletion skips the file when it has changed since."),
                DeletionOutcome = table.Column<string>(type: "text", nullable: true, comment: "Deleted, SkippedReferenced, SkippedChanged, Missing or Failed, persisted as text; null until a deletion processed the file. A processed orphan is never processed again."),
                ProcessedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ProxyOrphans", x => x.Id);
                table.ForeignKey(
                    name: "FK_ProxyOrphans_WorkItems_SweepId",
                    column: x => x.SweepId,
                    principalTable: "WorkItems",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            },
            comment: "A file under the proxy root that a ProxySweep found unreferenced by any ProxyFiles row, soft-deleted assets' included, and last written more than an hour before the scan. Written only by the Worker; the API reads it. Nothing is deleted until an admin asks, and a ProxyDeletion re-checks each file before it removes it.");

        migrationBuilder.CreateTable(
            name: "BurstChecks",
            columns: table => new
            {
                AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                CheckedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                IsCandidate = table.Column<bool>(type: "boolean", nullable: false, comment: "The photo has an EXIF capture time, a camera make and model, and a thumbnail; only candidates are grouped. False also when the original could not be read."),
                CameraBurstId = table.Column<string>(type: "text", nullable: true, comment: "Apple's BurstUUID from the original's maker note: photos of one storage config sharing it form one burst. Null when the camera wrote none.")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_BurstChecks", x => x.AssetId);
            },
            comment: "One row per photo burst detection has checked; no row means unchecked. Owned by the BurstDetection work item, which reads the original once when it checks a photo. A file edited in place loses its row, so it is checked again.");

        migrationBuilder.CreateTable(
            name: "Bursts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                PrimaryAssetId = table.Column<Guid>(type: "uuid", nullable: true, comment: "The stored cover, the earliest member. SetNull on delete, so deleting the cover's row (a storage config removal cascading to its assets) cannot fail on the burst; the next BurstDetection run picks a new cover or deletes the burst."),
                CreatedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Bursts", x => x.Id);
            },
            comment: "Groups photos of one storage config taken moments apart, so a flashback shows one memory rather than nine near-identical frames. Written only by the Worker's BurstDetection work item, which also repairs bursts: one left with fewer than two active members is deleted, and so is one with no members at all.");

        migrationBuilder.CreateTable(
            name: "MediaAssets",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                StorageConfigId = table.Column<Guid>(type: "uuid", nullable: false),
                BurstId = table.Column<Guid>(type: "uuid", nullable: true),
                PairedAssetId = table.Column<Guid>(type: "uuid", nullable: true, comment: "Live Photo pairing: the photo points at its video. The video is part of the photo, never a memory of its own, and has at most one photo (unique): pairing hands it over, reconciliation soft-deletes it with its photo and leaves a lone copy of it alone. Without its video the photo is shown as a still photo, so SetNull on delete."),
                IsLivePhotoVideo = table.Column<bool>(type: "boolean", nullable: false, comment: "Whether the row is a Live Photo's video: set when a photo is paired with it, never cleared, even when the photo lets go of it or is purged. Pairing soft-deletes a video its photo lets go of, and a flagged video crawled alone follows only its photo, so it is never a memory of its own (ADR 0019)."),
                FilePath = table.Column<string>(type: "text", nullable: false, comment: "Path relative to the storage config root. Not to be confused with ProxyFiles.ProxyPath, which is relative to the proxy root."),
                FileName = table.Column<string>(type: "text", nullable: false),
                ContentHash = table.Column<string>(type: "text", nullable: false, comment: "XXHash64 of the file contents. Dedup is deliberately CONFIG-SCOPED: the same bytes under two storage configs are two assets, which is what makes multi-user work. A global unique index on this column alone would break that and must never be added."),
                DateCaptured = table.Column<LocalDateTime>(type: "timestamp without time zone", nullable: true, comment: "The wall-clock time the file records it was captured. NULL when it records none: the asset is undated, never dated by the file's last-modified time, and is left out of On This Day and burst detection (ADR 0015)."),
                CaptureOffset = table.Column<int>(type: "integer", nullable: true, comment: "Seconds east of UTC that the file records with DateCaptured; NULL when it records none. Kept as recorded, even when it disagrees with CaptureZone (ADR 0015)."),
                CaptureSource = table.Column<string>(type: "text", nullable: true, comment: "Which kind of source DateCaptured came from; NULL exactly when DateCaptured is."),
                CaptureZone = table.Column<string>(type: "text", nullable: true, comment: "IANA time zone at the asset's position when it was ingested, looked up offline; NULL without a position. Never changes DateCaptured or CaptureOffset."),
                Month = table.Column<int>(type: "integer", nullable: true, comment: "Stored apart from DateCaptured so \"On This Day\" is an index lookup on (Month, Day) rather than an EXTRACT() scan over every row."),
                Day = table.Column<int>(type: "integer", nullable: true, comment: "See Month — the pair backs IX_MediaAsset_Flashback."),
                Year = table.Column<int>(type: "integer", nullable: true),
                MediaType = table.Column<string>(type: "text", nullable: false),
                IsSoftDeleted = table.Column<bool>(type: "boolean", nullable: false, comment: "Set by reconciliation when a complete crawl did not find the file, when its path now holds content stored at another path, or when its Live Photo's photo lets go of it. Soft rather than hard so the user's interactions survive, and a crawl that finds the file again clears it (auto-restore). SoftDeleteReason says which."),
                SoftDeleteReason = table.Column<string>(type: "text", nullable: true, comment: "Why the row is soft-deleted, a SoftDeleteReason name. Set with IsSoftDeleted and cleared with it (CK_MediaAssets_SoftDeleteReason), and shown to the owner in the list of soft-deleted assets."),
                LastSeenInStorage = table.Column<Instant>(type: "timestamp with time zone", nullable: false),
                FileModifiedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false, comment: "The file's last-modified time as a crawl last saw it, rewritten when a crawl sees another. Orders the Undated section only: never a capture date, and never read by On This Day or burst detection (ADR 0015)."),
                ArrivedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false, comment: "When the row last entered its state, stamped by the Worker: inserted, took new content, restored or soft-deleted. A list in Settings badges what arrived after the user's last visit of it (LibraryVisits).")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MediaAssets", x => x.Id);
                table.CheckConstraint("CK_MediaAssets_SoftDeleteReason", "\"IsSoftDeleted\" = (\"SoftDeleteReason\" IS NOT NULL)");
                table.ForeignKey(
                    name: "FK_MediaAssets_Bursts_BurstId",
                    column: x => x.BurstId,
                    principalTable: "Bursts",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_MediaAssets_MediaAssets_PairedAssetId",
                    column: x => x.PairedAssetId,
                    principalTable: "MediaAssets",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.SetNull);
                table.ForeignKey(
                    name: "FK_MediaAssets_StorageConfigs_StorageConfigId",
                    column: x => x.StorageConfigId,
                    principalTable: "StorageConfigs",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            },
            comment: "One row per media file, scoped to a storage config. Written ONLY by the Worker — the API never writes media data.");

        migrationBuilder.CreateTable(
            name: "Interactions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                UserId = table.Column<Guid>(type: "uuid", nullable: false),
                AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                IsStarred = table.Column<bool>(type: "boolean", nullable: false),
                IsLiked = table.Column<bool>(type: "boolean", nullable: false),
                HiddenAt = table.Column<Instant>(type: "timestamp with time zone", nullable: true, comment: "When the user last hid the asset; NULL while it is shown. Orders the user's hidden memories, newest first."),
                LastViewed = table.Column<Instant>(type: "timestamp with time zone", nullable: true),
                ViewCount = table.Column<int>(type: "integer", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Interactions", x => x.Id);
                table.ForeignKey(
                    name: "FK_Interactions_MediaAssets_AssetId",
                    column: x => x.AssetId,
                    principalTable: "MediaAssets",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_Interactions_Users_UserId",
                    column: x => x.UserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            },
            comment: "Per-user state for one asset. Never shared between users: two people looking at the same file each get their own row. Drives flashback weighting — hidden excludes, starred always includes and sorts first, liked raises DisplayWeight.");

        migrationBuilder.CreateTable(
            name: "Metadata",
            columns: table => new
            {
                AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                Description_Width = table.Column<int>(type: "integer", nullable: false),
                Description_Height = table.Column<int>(type: "integer", nullable: false),
                Description_Orientation = table.Column<int>(type: "integer", nullable: false, defaultValue: 1, comment: "EXIF orientation value, 1-8 (1 = upright, also used when absent or invalid): from the container's irot and imir for a HEIC, composed in the order its ipma lists them, the video track's rotation for a video, and the EXIF tag otherwise. Kept as an EXIF value because 5 and 7 combine a rotation with a mirror and cannot be expressed as degrees; a reader converts, and for 5-8 swaps Width/Height. Proxies are already upright and a video's player applies its own rotation, so rotate neither by it."),
                Description_Latitude = table.Column<double>(type: "double precision", nullable: true),
                Description_Longitude = table.Column<double>(type: "double precision", nullable: true),
                Description_CameraMake = table.Column<string>(type: "text", nullable: true),
                Description_CameraModel = table.Column<string>(type: "text", nullable: true),
                Description_LensModel = table.Column<string>(type: "text", nullable: true),
                Description_DurationInSeconds = table.Column<int>(type: "integer", nullable: true),
                Blurhash = table.Column<string>(type: "text", nullable: true, comment: "BlurHash placeholder string (4x3 components), computed by the Worker from the upright image. Kept here rather than as a proxy file so a response needs no disk read for it. A video's is computed from its poster. Null for assets ingested before the column existed, which are not backfilled.")
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Metadata", x => x.AssetId);
                table.ForeignKey(
                    name: "FK_Metadata_MediaAssets_AssetId",
                    column: x => x.AssetId,
                    principalTable: "MediaAssets",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            },
            comment: "What a file records in its EXIF, XMP, IPTC, QuickTime or AVI metadata, 1:1 with MediaAsset and keyed by it — there is no separate Id. Populated by MetadataExtractionMiddleware; every field is best-effort, because a file may record none of it.");

        migrationBuilder.CreateTable(
            name: "ProxyFiles",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                AssetId = table.Column<Guid>(type: "uuid", nullable: false),
                ProxyPath = table.Column<string>(type: "text", nullable: false, comment: "Path relative to the proxy root, sharded by CONTENT rather than by ingestion attempt so a retry overwrites its own debris instead of stranding it. IProxyDirectoryStrategy is the single place that rule lives."),
                ProxyType = table.Column<string>(type: "text", nullable: false, comment: "Thumbnail, WebVideo, FullPreview or CompactPreview, persisted as text. The BlurHash placeholder is not a proxy: it is the Metadata.Blurhash column."),
                SizeBytes = table.Column<long>(type: "bigint", nullable: false),
                CreatedAt = table.Column<Instant>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ProxyFiles", x => x.Id);
                table.ForeignKey(
                    name: "FK_ProxyFiles_MediaAssets_AssetId",
                    column: x => x.AssetId,
                    principalTable: "MediaAssets",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            },
            comment: "One row per generated artefact on the local SSD. An asset has several, but at most one per ProxyType, so of two attempts racing to add the same proxy only one row lands. Written only by ProxyStagingWriter, at the moment the file reaches its final name.");

        migrationBuilder.CreateIndex(
            name: "IX_BurstChecks_CameraBurstId",
            table: "BurstChecks",
            column: "CameraBurstId");

        migrationBuilder.CreateIndex(
            name: "IX_Bursts_PrimaryAssetId",
            table: "Bursts",
            column: "PrimaryAssetId");

        migrationBuilder.CreateIndex(
            name: "IX_Interactions_AssetId",
            table: "Interactions",
            column: "AssetId");

        migrationBuilder.CreateIndex(
            name: "IX_Interactions_UserId_AssetId",
            table: "Interactions",
            columns: new[] { "UserId", "AssetId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Invites_CreatedByUserId",
            table: "Invites",
            column: "CreatedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_Invites_TokenHash",
            table: "Invites",
            column: "TokenHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_Invites_UsedByUserId",
            table: "Invites",
            column: "UsedByUserId");

        migrationBuilder.CreateIndex(
            name: "IX_MediaAsset_Flashback",
            table: "MediaAssets",
            columns: new[] { "Month", "Day" });

        migrationBuilder.CreateIndex(
            name: "IX_MediaAssets_Active",
            table: "MediaAssets",
            column: "IsSoftDeleted",
            filter: "\"IsSoftDeleted\" = false");

        migrationBuilder.CreateIndex(
            name: "IX_MediaAssets_BurstId",
            table: "MediaAssets",
            column: "BurstId");

        migrationBuilder.CreateIndex(
            name: "IX_MediaAssets_PairedAssetId",
            table: "MediaAssets",
            column: "PairedAssetId",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_mediaassets_storageconfigid_contenthash_active",
            table: "MediaAssets",
            columns: new[] { "StorageConfigId", "ContentHash" },
            unique: true,
            filter: "\"IsSoftDeleted\" = false");

        migrationBuilder.CreateIndex(
            name: "ix_mediaassets_storageconfigid_contenthash_softdeleted",
            table: "MediaAssets",
            columns: new[] { "StorageConfigId", "ContentHash" },
            filter: "\"IsSoftDeleted\" = true");

        migrationBuilder.CreateIndex(
            name: "IX_MediaAssets_StorageConfigId_DateCaptured",
            table: "MediaAssets",
            columns: new[] { "StorageConfigId", "DateCaptured" });

        migrationBuilder.CreateIndex(
            name: "IX_MediaAssets_StorageConfigId_FilePath",
            table: "MediaAssets",
            columns: new[] { "StorageConfigId", "FilePath" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_proxyfiles_assetid_proxytype",
            table: "ProxyFiles",
            columns: new[] { "AssetId", "ProxyType" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_proxyfiles_proxypath",
            table: "ProxyFiles",
            column: "ProxyPath")
            .Annotation("Npgsql:IndexOperators", new[] { "text_pattern_ops" });

        migrationBuilder.CreateIndex(
            name: "ix_proxyorphans_sweepid_proxypath",
            table: "ProxyOrphans",
            columns: new[] { "SweepId", "ProxyPath" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokens_ReplacedById",
            table: "RefreshTokens",
            column: "ReplacedById",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokens_TokenHash",
            table: "RefreshTokens",
            column: "TokenHash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_RefreshTokens_UserId_ExpiresAt",
            table: "RefreshTokens",
            columns: new[] { "UserId", "ExpiresAt" });

        migrationBuilder.CreateIndex(
            name: "IX_SignInFailures_ExpiresAt",
            table: "SignInFailures",
            column: "ExpiresAt");

        migrationBuilder.CreateIndex(
            name: "IX_StorageConfigs_RootPath",
            table: "StorageConfigs",
            column: "RootPath",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_StorageConfigs_UserId",
            table: "StorageConfigs",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "ix_users_email",
            table: "Users",
            column: "Email",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_users_username",
            table: "Users",
            column: "Username",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_WorkerPresences_UserId",
            table: "WorkerPresences",
            column: "UserId");

        migrationBuilder.CreateIndex(
            name: "ix_workitems_claim",
            table: "WorkItems",
            column: "RequestedAt",
            filter: "\"Status\" = 'Queued'");

        migrationBuilder.CreateIndex(
            name: "ix_workitems_dedupkey_queued",
            table: "WorkItems",
            column: "DedupKey",
            unique: true,
            filter: "\"Status\" = 'Queued' AND \"DedupKey\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "ix_workitems_lease",
            table: "WorkItems",
            column: "LeaseUntil",
            filter: "\"Status\" = 'Running'");

        migrationBuilder.CreateIndex(
            name: "IX_WorkItems_RequestedBy",
            table: "WorkItems",
            column: "RequestedBy");

        migrationBuilder.CreateIndex(
            name: "ix_workitems_storageconfig_running",
            table: "WorkItems",
            column: "StorageConfigId",
            unique: true,
            filter: "\"Status\" = 'Running' AND \"StorageConfigId\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_WorkItems_StorageConfigId",
            table: "WorkItems",
            column: "StorageConfigId");

        migrationBuilder.CreateIndex(
            name: "IX_WorkItems_UpdatedAt",
            table: "WorkItems",
            column: "UpdatedAt");

        migrationBuilder.AddForeignKey(
            name: "FK_BurstChecks_MediaAssets_AssetId",
            table: "BurstChecks",
            column: "AssetId",
            principalTable: "MediaAssets",
            principalColumn: "Id",
            onDelete: ReferentialAction.Cascade);

        migrationBuilder.AddForeignKey(
            name: "FK_Bursts_MediaAssets_PrimaryAssetId",
            table: "Bursts",
            column: "PrimaryAssetId",
            principalTable: "MediaAssets",
            principalColumn: "Id",
            onDelete: ReferentialAction.SetNull);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Bursts_MediaAssets_PrimaryAssetId",
            table: "Bursts");

        migrationBuilder.DropTable(
            name: "BurstChecks");

        migrationBuilder.DropTable(
            name: "IngestionFailures");

        migrationBuilder.DropTable(
            name: "Interactions");

        migrationBuilder.DropTable(
            name: "Invites");

        migrationBuilder.DropTable(
            name: "LibraryVisits");

        migrationBuilder.DropTable(
            name: "Metadata");

        migrationBuilder.DropTable(
            name: "ProxyFiles");

        migrationBuilder.DropTable(
            name: "ProxyOrphans");

        migrationBuilder.DropTable(
            name: "RefreshTokens");

        migrationBuilder.DropTable(
            name: "SeenDays");

        migrationBuilder.DropTable(
            name: "SignInFailures");

        migrationBuilder.DropTable(
            name: "WorkerPresences");

        migrationBuilder.DropTable(
            name: "WorkScheduleIntervals");

        migrationBuilder.DropTable(
            name: "WorkItems");

        migrationBuilder.DropTable(
            name: "MediaAssets");

        migrationBuilder.DropTable(
            name: "Bursts");

        migrationBuilder.DropTable(
            name: "StorageConfigs");

        migrationBuilder.DropTable(
            name: "Users");
    }
}
