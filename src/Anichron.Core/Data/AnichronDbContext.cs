using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Anichron.Core.Data;

public class AnichronDbContext(DbContextOptions<AnichronDbContext> options) : DbContext(options), IUnitOfWork
{
    private const string identityNormalizedComment =
        "Always stored trimmed and lowercased: an EF value converter applies "
        + "IdentityNormalizer.Normalize on every write and to every equality comparison against "
        + "this column, so the case-sensitive unique index cannot hold two spellings of one name.";

    public DbSet<User> Users => Set<User>();
    public DbSet<UserStorageConfig> StorageConfigs => Set<UserStorageConfig>();
    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
    public DbSet<Metadata> Metadata => Set<Metadata>();
    public DbSet<ProxyFile> ProxyFiles => Set<ProxyFile>();
    public DbSet<Burst> Bursts => Set<Burst>();
    public DbSet<BurstCheck> BurstChecks => Set<BurstCheck>();
    public DbSet<AssetInteraction> Interactions => Set<AssetInteraction>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Invite> Invites => Set<Invite>();
    public DbSet<WorkItem> WorkItems => Set<WorkItem>();
    public DbSet<ProxyOrphan> ProxyOrphans => Set<ProxyOrphan>();
    public DbSet<IngestionFailure> IngestionFailures => Set<IngestionFailure>();
    public DbSet<WorkerPresence> WorkerPresences => Set<WorkerPresence>();
    public DbSet<SeenDay> SeenDays => Set<SeenDay>();
    public DbSet<WorkScheduleInterval> WorkScheduleIntervals => Set<WorkScheduleInterval>();

    // Stryker disable all
    public async Task ExecuteInTransactionAsync(Func<Task> action, CancellationToken ct = default)
    {
        await using var tx = await Database.BeginTransactionAsync(ct);
        await action();
        await tx.CommitAsync(ct);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Stryker disable once Statement
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<AssetInteraction>(entity =>
        {
            entity.ToTable(t => t.HasComment(
                    "Per-user state for one asset. Never shared between users: two people looking at "
                    + "the same file each get their own row. Drives flashback weighting — hidden "
                    + "excludes, starred always includes and sorts first, liked raises DisplayWeight."
                ));
            entity.Property(i => i.HiddenAt).HasComment(
                "When the user last hid the asset; NULL while it is shown. Orders the user's hidden memories, "
                + "newest first.");
            entity.HasIndex(i => new { i.UserId, i.AssetId }).IsUnique().HasDatabaseName(InteractionIndexNames.OnePerUserAndAsset);
            entity.HasQueryFilter(i => !i.Asset.IsSoftDeleted);
        });

        modelBuilder.Entity<Burst>(entity =>
        {
            entity.ToTable(t => t.HasComment(
                    "Groups photos of one storage config taken moments apart, so a flashback shows one "
                    + "memory rather than nine near-identical frames. Written only by the Worker's "
                    + "BurstDetection work item, which also repairs bursts: one left with fewer than two "
                    + "active members is deleted, and so is one with no members at all."
                ));
            entity.Property(b => b.PrimaryAssetId).HasComment(
                "The stored cover, the earliest member. SetNull on delete, so deleting the cover's row "
                + "(a storage config removal cascading to its assets) cannot fail on the burst; the "
                + "next BurstDetection run picks a new cover or deletes the burst.");

            entity.HasOne(b => b.PrimaryAsset)
                .WithMany()
                .HasForeignKey(b => b.PrimaryAssetId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasQueryFilter(b => b.PrimaryAssetId == null || !b.PrimaryAsset!.IsSoftDeleted);
        });

        modelBuilder.Entity<BurstCheck>(entity =>
        {
            entity.ToTable(t => t.HasComment(
                    "One row per photo burst detection has checked; no row means unchecked. Owned by the "
                    + "BurstDetection work item, which reads the original once when it checks a photo. "
                    + "A file edited in place loses its row, so it is checked again."
                ));
            entity.Property(c => c.IsCandidate).HasComment(
                "The photo has an EXIF capture time, a camera make and model, and a thumbnail; only "
                + "candidates are grouped. False also when the original could not be read.");
            entity.Property(c => c.CameraBurstId).HasComment(
                "Apple's BurstUUID from the original's maker note: photos of one storage config "
                + "sharing it form one burst. Null when the camera wrote none.");
            entity.HasKey(c => c.AssetId);

            entity.HasOne(c => c.Asset)
                  .WithOne()
                  .HasForeignKey<BurstCheck>(c => c.AssetId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(c => c.CameraBurstId);
            entity.HasQueryFilter(c => !c.Asset.IsSoftDeleted);
        });

        modelBuilder.Entity<MediaAsset>(entity =>
        {
            entity.ToTable(t =>
            {
                t.HasComment(
                    "One row per media file, scoped to a storage config. Written ONLY by the Worker — "
                    + "the API never writes media data.");
                t.HasCheckConstraint(
                    MediaAssetIndexNames.SoftDeleteReasonSetWhenSoftDeleted,
                    @"""IsSoftDeleted"" = (""SoftDeleteReason"" IS NOT NULL)");
            });
            entity.Property(m => m.ContentHash).HasComment(
                "XXHash64 of the file contents. Dedup is deliberately CONFIG-SCOPED: the same "
                + "bytes under two storage configs are two assets, which is what makes multi-user "
                + "work. A global unique index on this column alone would break that and must "
                + "never be added.");
            entity.Property(m => m.FilePath).HasComment(
                "Path relative to the storage config root. Not to be confused with "
                + "ProxyFiles.ProxyPath, which is relative to the proxy root.");
            entity.Property(m => m.DateCaptured).HasComment(
                "The wall-clock time the file records it was captured. NULL when it records none: the asset "
                + "is undated, never dated by the file's last-modified time, and is left out of On This Day "
                + "and burst detection (ADR 0015).");
            entity.Ignore(m => m.Captured);
            entity.Property(m => m.CaptureOffset)
                  .HasConversion(new ValueConverter<Offset, int>(offset => offset.Seconds, seconds => Offset.FromSeconds(seconds)))
                  .HasComment(
                      "Seconds east of UTC that the file records with DateCaptured; NULL when it records none. "
                      + "Kept as recorded, even when it disagrees with CaptureZone (ADR 0015).");
            entity.Property(m => m.CaptureSource).HasConversion<string>().HasComment(
                "Which kind of source DateCaptured came from; NULL exactly when DateCaptured is.");
            entity.Property(m => m.CaptureZone).HasComment(
                "IANA time zone at the asset's position when it was ingested, looked up offline; NULL without "
                + "a position. Never changes DateCaptured or CaptureOffset.");
            entity.Property(m => m.Month).HasComment(
                "Stored apart from DateCaptured so \"On This Day\" is an index lookup on "
                + "(Month, Day) rather than an EXTRACT() scan over every row.");
            entity.Property(m => m.Day).HasComment(
                "See Month — the pair backs IX_MediaAsset_Flashback.");
            entity.Property(m => m.PairedAssetId).HasComment(
                "Live Photo pairing: the photo points at its video. The video is part of the photo, never a "
                + "memory of its own, and has at most one photo (unique): pairing hands it over, reconciliation "
                + "soft-deletes it with its photo and leaves a lone copy of it alone. Without its video the photo "
                + "is shown as a still photo, so SetNull on delete.");
            entity.Property(m => m.IsLivePhotoVideo).HasComment(
                "Whether the row is a Live Photo's video: set when a photo is paired with it, never cleared, even "
                + "when the photo lets go of it or is purged. Pairing soft-deletes a video its photo lets go of, and "
                + "a flagged video crawled alone follows only its photo, so it is never a memory of its own (ADR 0019).");
            entity.Property(m => m.IsSoftDeleted).HasComment(
                "Set by reconciliation when a complete crawl did not find the file, when its path "
                + "now holds content stored at another path, or when its Live Photo's photo lets go of it. "
                + "Soft rather than hard so the user's interactions survive, and a crawl that finds the "
                + "file again clears it (auto-restore). SoftDeleteReason says which.");
            entity.Property(m => m.SoftDeleteReason).HasConversion<string>().HasComment(
                "Why the row is soft-deleted, a SoftDeleteReason name. Set with IsSoftDeleted and "
                + "cleared with it (CK_MediaAssets_SoftDeleteReason), and shown to the owner in the list of "
                + "soft-deleted assets.");

            // Composite Index for "On This Day" (Optimized for Flashbacks)
            entity.HasIndex(m => new { m.Month, m.Day }).HasDatabaseName("IX_MediaAsset_Flashback");

            // One active asset per (config, hash)
            entity.HasIndex(m => new { m.StorageConfigId, m.ContentHash }, MediaAssetIndexNames.ActiveContentHashUnique)
                  .IsUnique()
                  .HasFilter(@"""IsSoftDeleted"" = false");

            entity.HasIndex(m => new { m.StorageConfigId, m.ContentHash }, MediaAssetIndexNames.SoftDeletedContentHash)
                  .HasFilter(@"""IsSoftDeleted"" = true");

            // Unique Constraint: One file path per storage config
            entity.HasIndex(m => new { m.StorageConfigId, m.FilePath })
                  .IsUnique()
                  .HasDatabaseName(MediaAssetIndexNames.FilePathUnique);

            entity.HasIndex(m => new { m.StorageConfigId, m.DateCaptured });

            entity.HasIndex(m => m.PairedAssetId)
                  .IsUnique()
                  .HasDatabaseName(MediaAssetIndexNames.PairedAssetIdUnique);

            // Self-Reference (Paired Asset)
            entity.HasOne(m => m.PairedAsset)
                  .WithMany()
                  .HasForeignKey(m => m.PairedAssetId)
                  .OnDelete(DeleteBehavior.SetNull);

            // N:1 with Burst
            entity.HasOne(m => m.Burst)
                  .WithMany(b => b.Assets)
                  .HasForeignKey(m => m.BurstId)
                  .OnDelete(DeleteBehavior.SetNull); // Keeping the photo if the burst is dissolved

            // 1:N with ProxyFiles
            // Stryker disable once Statement
            entity.HasMany(m => m.ProxyFiles)
                  .WithOne(p => p.Asset)
                  .HasForeignKey(p => p.AssetId)
                  .OnDelete(DeleteBehavior.Cascade);

            // 1:N with Interactions
            // Stryker disable once Statement
            entity.HasMany(m => m.Interactions)
                  .WithOne(i => i.Asset)
                  .HasForeignKey(i => i.AssetId);

            // Partial index covering only active (non-deleted) assets
            entity.HasIndex(m => m.IsSoftDeleted)
                  .HasFilter(@"""IsSoftDeleted"" = false")
                  .HasDatabaseName("IX_MediaAssets_Active");

            // Global Query Filter: Hide soft-deleted files by default
            entity.HasQueryFilter(m => !m.IsSoftDeleted);

            // Enum Conversion
            entity.Property(m => m.MediaType).HasConversion<string>();
        });

        modelBuilder.Entity<Metadata>(entity =>
        {
            entity.ToTable(t => t.HasComment(
                    "What a file records in its EXIF, XMP, IPTC, QuickTime or AVI metadata, 1:1 with MediaAsset and "
                    + "keyed by it — there is no separate Id. Populated by MetadataExtractionMiddleware; every field "
                    + "is best-effort, because a file may record none of it."
                ));
            entity.OwnsOne(m => m.Description, description => description.Property(d => d.Orientation)
                  .HasDefaultValue(ExifOrientation.Upright)
                  .HasComment(
                      "EXIF orientation value, 1-8 (1 = upright, also used when absent or invalid): "
                      + "from the container's irot and imir for a HEIC, composed in the order its ipma lists them, "
                      + "the video track's rotation for a video, "
                      + "and the EXIF tag otherwise. Kept as an EXIF value because 5 and 7 combine a "
                      + "rotation with a mirror and cannot be expressed as degrees; a reader converts, "
                      + "and for 5-8 swaps Width/Height. Proxies are already upright and a video's "
                      + "player applies its own rotation, so rotate neither by it."));
            entity.Property(m => m.Blurhash).HasComment(
                "BlurHash placeholder string (4x3 components), computed by the Worker from the "
                + "upright image. Kept here rather than as a proxy file so a response needs no disk "
                + "read for it. A video's is computed from its poster. Null for assets ingested "
                + "before the column existed, which are not backfilled.");
            entity.HasKey(m => m.AssetId);

            // 1:1 with MediaAsset
            // Stryker disable once Statement
            entity.HasOne(m => m.Asset)
                  .WithOne(a => a.Metadata)
                  .HasForeignKey<Metadata>(m => m.AssetId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasQueryFilter(e => !e.Asset.IsSoftDeleted);
        });

        modelBuilder.Entity<ProxyFile>(entity =>
        {
            entity.ToTable(t => t.HasComment(
                    "One row per generated artefact on the local SSD. An asset has several, but at "
                    + "most one per ProxyType, so of two attempts racing to add the same proxy only one "
                    + "row lands. Written only by ProxyStagingWriter, at the moment the file reaches "
                    + "its final name."
                ));
            entity.Property(p => p.ProxyPath).HasComment(
                "Path relative to the proxy root, sharded by CONTENT rather than by ingestion "
                + "attempt so a retry overwrites its own debris instead of stranding it. "
                + "IProxyDirectoryStrategy is the single place that rule lives.");
            entity.Property(p => p.ProxyType).HasComment(
                "Thumbnail, WebVideo, FullPreview or CompactPreview, persisted as text. The BlurHash placeholder "
                + "is not a proxy: it is the Metadata.Blurhash column.");

            entity.HasIndex(p => new { p.AssetId, p.ProxyType })
                  .IsUnique()
                  .HasDatabaseName(ProxyFileIndexNames.OnePerAssetAndType);
            entity.HasIndex(p => p.ProxyPath)
                  .HasOperators("text_pattern_ops")
                  .HasDatabaseName(ProxyFileIndexNames.ProxyPath);
            entity.Property(p => p.ProxyType).HasConversion<string>();
            entity.HasQueryFilter(e => !e.Asset.IsSoftDeleted);
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.ToTable(t => t.HasComment(
                    "Issued and revoked by the API; expired rows are swept by the Worker's "
                    + "TokenCleanup work item. One of the few tables both services touch."
                ));
            entity.Property(r => r.TokenHash).HasComment(
                "Hash, never the token itself — a database disclosure must not hand out usable "
                + "sessions.");

            entity.Property(r => r.ReplacedById).HasComment(
                "The token this one was rotated into. Presenting this token shortly after RevokedAt, "
                + "while that one is still active, is a lost refresh response, not theft: the "
                + "successor is rotated in its place (ADR 0017 sets the window).");

            entity.HasIndex(r => r.TokenHash).IsUnique();
            entity.HasIndex(r => new { r.UserId, r.ExpiresAt });

            entity.HasOne(r => r.ReplacedBy)
                  .WithOne()
                  .HasForeignKey<RefreshToken>(r => r.ReplacedById)
                  .OnDelete(DeleteBehavior.SetNull);

            // Stryker disable once Statement
            entity.HasOne(r => r.User)
                  .WithMany(u => u.RefreshTokens)
                  .HasForeignKey(r => r.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Invite>(entity =>
        {
            entity.ToTable(t => t.HasComment(
                    "Admin-issued registration tokens. Registration requires one; the first user "
                    + "(bootstrap admin) is exempt. Redemption is a read-then-write race, which is "
                    + "why this is the only table carrying a concurrency token."
                ));
            entity.Property(i => i.TokenHash).HasComment(
                "Hash, never the token itself. 44 chars — base64 of a 32-byte value.");

            entity.HasIndex(i => i.TokenHash).IsUnique();
            entity.Property(i => i.TokenHash).HasMaxLength(44);

            // xmin is a Postgres system column incremented on every UPDATE.
            // Npgsql recognises the "xmin" column name and excludes it from migrations.
            entity.Property<uint>("xmin")
                  .HasColumnName("xmin")
                  .ValueGeneratedOnAddOrUpdate()
                  .IsConcurrencyToken();

            entity.HasOne(i => i.CreatedBy)
                  .WithMany()
                  .HasForeignKey(i => i.CreatedByUserId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(i => i.UsedBy)
                  .WithMany()
                  .HasForeignKey(i => i.UsedByUserId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable(t => t.HasComment(
                    "Owns storage configs and interactions. All identity writes happen in the API; "
                    + "the Worker only reads."
                ));
            entity.Property(u => u.PasswordHash).HasComment(
                "Argon2id. The parameters live with the hasher, not here, so rotating them does "
                + "not require a migration.");
            entity.Property(u => u.MustChangePassword).HasComment(
                "Set by an admin reset. Every protected route then answers 403 except the handful "
                + "needed to change it.");
            entity.Property(u => u.StoryYearTransitionEnabled).HasComment(
                "Whether to show an animated year number overlay when the story viewer moves to a different year group.");
            entity.Property(u => u.Language).HasMaxLength(User.LanguageMaxLength).HasComment(
                "A language tag, checked only for shape. Null follows the browser. The UI owns the list "
                + "of languages and treats a tag it cannot show as null.");

            entity.Property(u => u.Username)
                  .HasConversion(v => IdentityNormalizer.Normalize(v), v => v)
                  .HasComment(identityNormalizedComment);
            entity.Property(u => u.Email)
                  .HasConversion(v => IdentityNormalizer.Normalize(v), v => v)
                  .HasComment(identityNormalizedComment);

            entity.HasIndex(u => u.Username).IsUnique().HasDatabaseName(UserIndexNames.UsernameUnique);
            entity.HasIndex(u => u.Email).IsUnique().HasDatabaseName(UserIndexNames.EmailUnique);

            // 1:N with StorageConfig
            // Stryker disable once Statement
            entity.HasMany(u => u.StorageConfigs)
                  .WithOne(s => s.User)
                  .HasForeignKey(s => s.UserId);

            // 1:N with Interactions
            // Stryker disable once Statement
            entity.HasMany(u => u.Interactions)
                  .WithOne(i => i.User)
                  .HasForeignKey(i => i.UserId);
        });

        modelBuilder.Entity<UserStorageConfig>(entity =>
        {
            entity.ToTable(t => t.HasComment(
                    "A storage root assigned to one user. This is the boundary that scopes assets to a "
                    + "user and lets several Workers each monitor a separate config."
                ));
            entity.Property(s => s.RootPath).HasComment(
                "GLOBALLY unique, not per user: a path cannot be assigned to two configs across "
                + "all users. Two users indexing the same directory would duplicate every asset "
                + "and let one user's config removal cascade away the other's rows.");

            // Stryker disable once Statement
            entity.HasIndex(s => s.UserId);
            entity.HasIndex(s => s.RootPath).IsUnique().HasDatabaseName(StorageConfigIndexNames.RootPathUnique);

            // 1:N with MediaAsset
            // Stryker disable once Statement
            entity.HasMany(s => s.Assets)
                  .WithOne(a => a.StorageConfig)
                  .HasForeignKey(a => a.StorageConfigId);
        });

        modelBuilder.Entity<WorkItem>(entity =>
        {
            entity.ToTable(t => t.HasComment(
                    "Durable work for the Worker, scheduled by Workers or requested by an admin. "
                    + "Only IWorkQueue inserts rows; the API's only other write is an admin's cancel, and "
                    + "every other state change belongs to the Worker's executor. Delivery is at least "
                    + "once, so handlers start from scratch and converge."
                ));
            entity.Property(w => w.Kind).HasConversion<string>().HasComment(
                "WorkKind, persisted as text. Picks the payload type and the handler through the "
                + "registry, never through a switch.");
            entity.Property(w => w.Payload).HasColumnType("jsonb").HasComment(
                "The kind's IWorkPayload, serialised with System.Text.Json and NodaTime settings.");
            entity.Property(w => w.DedupKey).HasComment(
                "Opt-in coalescing. While an item with this key is Queued, enqueueing the same key "
                + "returns that item instead of adding a second; the partial unique index enforces it.");
            entity.Property(w => w.StorageConfigId).HasComment(
                "The storage config the work belongs to, or null for unscoped work. A per-user Worker "
                + "claims only its user's configs and unscoped work; deleting the config deletes its items. "
                + "At most one item per config is Running, across all Workers, so two attempts never touch "
                + "one config's files at once: the claim passes over a busy config, and a partial unique "
                + "index rejects a racing second claim.");
            entity.Property(w => w.RequestedBy).HasComment(
                "The user who asked for the work: an admin, or the owner of the assets a purge forgets; null when a Worker's scheduler enqueued it.");
            entity.Property(w => w.Status).HasConversion<string>().HasComment(
                "Queued, Running, Succeeded, Failed or Cancelled, persisted as text.");
            entity.Property(w => w.Attempt).HasComment(
                "Incremented by every claim. Every write a Worker makes while running an item is "
                + "fenced by (Id, Attempt), so an attempt that lost its lease changes nothing.");
            entity.Property(w => w.Stalls).HasComment(
                "Lease expiries, counted by lease recovery. A graceful shutdown hands the item back "
                + "without counting one; the item fails as stalled once the limit is reached.");
            entity.Property(w => w.ClaimedBy).HasComment(
                "The claiming Worker's name from WorkerName.Of: its user, or * for every user, at its host. "
                + "Matches WorkerPresences.Name, which names the Worker's current item.");
            entity.Property(w => w.LeaseUntil).HasComment(
                "Extended by every heartbeat. A Running item past it belongs to a dead or paused "
                + "Worker and goes back to the queue.");
            entity.Property(w => w.UpdatedAt).HasComment(
                "Moves on every insert, claim and transition, and on a heartbeat only when the progress "
                + "snapshot changed, so a reader can ask what changed since a point in time.");
            entity.Property(w => w.CancelRequestedAt).HasComment(
                "When an admin asked to cancel the item. A Queued item is cancelled at once; a Running "
                + "one keeps running until the Worker's next heartbeat reads this and cancels its handler. "
                + "A requested item is never queued again: release and lease recovery end it Cancelled. "
                + "A cancelled periodic item counts as that run, so the next one follows a full interval later.");
            entity.Property(w => w.ProgressTotal).HasComment(
                "With ProgressDone, the latest progress snapshot (done, optional total), overwritten by "
                + "each heartbeat; no history is kept.");
            entity.Property(w => w.Result).HasColumnType("jsonb").HasComment(
                "The handler's results summary, written when the item succeeds, or when it is "
                + "cancelled after its handler returned one; a Cancelled item's results are partial.");

            entity.HasIndex(w => w.RequestedAt)
                  .HasFilter(@"""Status"" = 'Queued'")
                  .HasDatabaseName("ix_workitems_claim");
            entity.HasIndex(w => w.DedupKey)
                  .IsUnique()
                  .HasFilter(@"""Status"" = 'Queued' AND ""DedupKey"" IS NOT NULL")
                  .HasDatabaseName(WorkItemIndexNames.QueuedDedupKeyUnique);
            entity.HasIndex(w => w.StorageConfigId);
            entity.HasIndex(w => w.StorageConfigId, WorkItemIndexNames.RunningStorageConfigUnique)
                  .IsUnique()
                  .HasFilter(@"""Status"" = 'Running' AND ""StorageConfigId"" IS NOT NULL");
            entity.HasIndex(w => w.LeaseUntil)
                  .HasFilter(@"""Status"" = 'Running'")
                  .HasDatabaseName("ix_workitems_lease");
            entity.HasIndex(w => w.UpdatedAt);

            entity.HasOne<UserStorageConfig>()
                  .WithMany()
                  .HasForeignKey(w => w.StorageConfigId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne<User>()
                  .WithMany()
                  .HasForeignKey(w => w.RequestedBy)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<IngestionFailure>(entity =>
        {
            entity.ToTable(t => t.HasComment(
                    "A file of a storage config whose ingestion failed on its last attempted crawl. Written only "
                    + "by the Worker's crawl, once per crawl: a success or a complete walk that no longer finds "
                    + "the file deletes the row. The API never reads it, since its paths are media data."
                ));
            entity.Property(f => f.FilePath).HasComment(
                "The item's primary path relative to the storage config root, as MediaAssets.FilePath: a Live "
                + "Photo's photo.");
            entity.Property(f => f.Fingerprint).HasComment(
                "Length and last-write time of each of the item's files, taken before the failed attempt read "
                + "them. A crawl that sees another fingerprint tries the file at once.");
            entity.Property(f => f.Failures).HasComment(
                "Consecutive crawls whose attempt failed on this fingerprint; a changed fingerprint starts again at 1.");
            entity.Property(f => f.Reason).HasMaxLength(IngestionFailure.ReasonMaxLength).HasComment(
                "The last failure's exception type and message, truncated.");
            entity.Property(f => f.RetryAfter).HasComment(
                "A crawl before this time skips the file while its fingerprint holds. The delay doubles with "
                + "each failure, up to Worker:IngestionRetryMaxDays.");

            entity.HasKey(f => new { f.StorageConfigId, f.FilePath });

            entity.HasOne<UserStorageConfig>()
                  .WithMany()
                  .HasForeignKey(f => f.StorageConfigId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ProxyOrphan>(entity =>
        {
            entity.ToTable(t => t.HasComment(
                    "A file under the proxy root that a ProxySweep found unreferenced by any ProxyFiles row, "
                    + "soft-deleted assets' included, and last written more than an hour before the scan. "
                    + "Written only by the Worker; the API reads it. Nothing is deleted until an admin asks, "
                    + "and a ProxyDeletion re-checks each file before it removes it."
                ));
            entity.Property(o => o.SweepId).HasComment(
                "The ProxySweep work item that found the file; retention of the item purges its report.");
            entity.Property(o => o.ProxyPath).HasComment(
                "Path relative to the proxy root, compared as is with ProxyFiles.ProxyPath.");
            entity.Property(o => o.StorageConfigId).HasComment(
                "The storage config named by the file's directory, read through IProxyDirectoryStrategy; "
                + "null when the path names none. No foreign key: the config may be gone already, or go later.");
            entity.Property(o => o.SizeBytes).HasComment(
                "Size at the scan. A deletion skips the file when its size has changed since.");
            entity.Property(o => o.LastWriteTime).HasComment(
                "Last write time at the scan, truncated to microseconds. A deletion skips the file when it "
                + "has changed since.");
            entity.Property(o => o.DeletionOutcome).HasConversion<string>().HasComment(
                "Deleted, SkippedReferenced, SkippedChanged, Missing or Failed, persisted as text; null until "
                + "a deletion processed the file. A processed orphan is never processed again.");

            entity.HasIndex(o => new { o.SweepId, o.ProxyPath })
                  .IsUnique()
                  .HasDatabaseName(ProxyOrphanIndexNames.OnePerSweepAndPath);

            entity.HasOne<WorkItem>()
                  .WithMany()
                  .HasForeignKey(o => o.SweepId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WorkerPresence>(entity =>
        {
            entity.ToTable(t => t.HasComment(
                    "A Worker and the users it serves, refreshed on every poll. Written only by the Worker; "
                    + "the API reads it. WorkItemRetention deletes a row expired for longer than the retention."
                ));
            entity.HasKey(w => w.Name);
            entity.Property(w => w.Name).HasComment(
                "The Worker's claimant name, as in WorkItems.ClaimedBy: its user, or * for every user, at its host.");
            entity.Property(w => w.UserId).HasComment(
                "The user whose storage configs the Worker serves; null for every user's. Deleting the user "
                + "deletes the row: the Worker's beats then fail, it still claims unscoped items until it stops, "
                + "and it refuses to start again.");
            entity.Property(w => w.LastSeenAt).HasComment("The Worker's last beat, or its graceful stop.");
            entity.Property(w => w.ExpiresAt).HasComment(
                "The Worker counts as running until then: a lease past its last beat, or its graceful stop.");

            entity.HasOne<User>()
                  .WithMany()
                  .HasForeignKey(w => w.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SeenDay>(entity =>
        {
            entity.ToTable(t => t.HasComment(
                    "A calendar date whose On This Day the user played as a story up to its last memory. Written "
                    + "by the API when the story reaches that memory, never unset or pruned; deleted with the user."
                ));
            entity.HasKey(s => new { s.UserId, s.Date }).HasName(SeenDayKeyNames.OnePerUserAndDate);
            entity.Property(s => s.UserId).HasComment("The user who saw the day; seen is never shared between users.");
            entity.Property(s => s.Date).HasComment(
                "The day seen, the year included: the same day and month next year starts unseen.");
            entity.Property(s => s.SeenAt).HasComment(
                "When the story first reached the day's last memory; a later watch keeps it.");

            entity.HasOne<User>()
                  .WithMany()
                  .HasForeignKey(s => s.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WorkScheduleInterval>(entity =>
        {
            entity.ToTable(t =>
            {
                t.HasComment(
                    "How often each periodic kind runs, one row per kind for every storage config alike. The migration "
                    + "seeds the rows; only the API changes an interval, and every Worker reads them at each scheduler tick.");
                t.HasCheckConstraint(
                    WorkScheduleIntervalNames.IntervalWithinBounds,
                    $@"""IntervalHours"" BETWEEN {WorkScheduleInterval.MinHours} AND {WorkScheduleInterval.MaxHours}");
            });
            entity.HasKey(i => i.Kind);
            entity.Property(i => i.Kind).HasConversion<string>().HasComment("WorkKind, persisted as text, as in WorkItems.Kind.");
            entity.Property(i => i.IntervalHours).HasComment(
                "Whole hours from a schedule's last finish until it is due again. No schedule can be switched off.");
            entity.HasData(
                new WorkScheduleInterval { Kind = WorkKind.Crawl, IntervalHours = 4 },
                new WorkScheduleInterval { Kind = WorkKind.BurstDetection, IntervalHours = 4 },
                new WorkScheduleInterval { Kind = WorkKind.CompactPreview, IntervalHours = 4 },
                new WorkScheduleInterval { Kind = WorkKind.TokenCleanup, IntervalHours = 24 },
                new WorkScheduleInterval { Kind = WorkKind.WorkItemRetention, IntervalHours = 24 });
        });
    }
}
