using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Anichron.Core.Data.Configuration;

internal sealed class MediaAssetConfiguration : IEntityTypeConfiguration<MediaAsset>
{
    public void Configure(EntityTypeBuilder<MediaAsset> builder)
    {
        builder.ToTable(t =>
        {
            t.HasComment(
                "One row per media file, scoped to a storage config. Written ONLY by the Worker — "
                + "the API never writes media data.");
            t.HasCheckConstraint(
                MediaAssetIndexNames.SoftDeleteReasonSetWhenSoftDeleted,
                @"""IsSoftDeleted"" = (""SoftDeleteReason"" IS NOT NULL)");
        });
        builder.Property(m => m.ContentHash).HasComment(
            "XXHash64 of the file contents. Dedup is deliberately CONFIG-SCOPED: the same "
            + "bytes under two storage configs are two assets, which is what makes multi-user "
            + "work. A global unique index on this column alone would break that and must "
            + "never be added.");
        builder.Property(m => m.FilePath).HasComment(
            "Path relative to the storage config root. Not to be confused with "
            + "ProxyFiles.ProxyPath, which is relative to the proxy root.");
        builder.Property(m => m.DateCaptured).HasComment(
            "The wall-clock time the file records it was captured. NULL when it records none: the asset "
            + "is undated, never dated by the file's last-modified time, and is left out of On This Day "
            + "and burst detection (ADR 0015).");
        builder.Ignore(m => m.Captured);
        builder.Property(m => m.FileModifiedAt).HasComment(
            "The file's last-modified time as a crawl last saw it, rewritten when a crawl sees another. "
            + "Orders the Undated section only: never a capture date, and never read by On This Day or "
            + "burst detection (ADR 0015).");
        builder.Property(m => m.ArrivedAt).HasComment(
            "When the row last entered its state, stamped by the Worker: inserted, took new content, restored "
            + "or soft-deleted. A list in Settings badges what arrived after the user's last visit of it "
            + "(LibraryVisits).");
        builder.Property(m => m.CaptureOffset)
              .HasConversion(new ValueConverter<Offset, int>(offset => offset.Seconds, seconds => Offset.FromSeconds(seconds)))
              .HasComment(
                  "Seconds east of UTC that the file records with DateCaptured; NULL when it records none. "
                  + "Kept as recorded, even when it disagrees with CaptureZone (ADR 0015).");
        builder.Property(m => m.CaptureSource).HasConversion<string>().HasComment(
            "Which kind of source DateCaptured came from; NULL exactly when DateCaptured is.");
        builder.Property(m => m.CaptureZone).HasComment(
            "IANA time zone at the asset's position when it was ingested, looked up offline; NULL without "
            + "a position. Never changes DateCaptured or CaptureOffset.");
        builder.Property(m => m.Month).HasComment(
            "Stored apart from DateCaptured so \"On This Day\" is an index lookup on "
            + "(Month, Day) rather than an EXTRACT() scan over every row.");
        builder.Property(m => m.Day).HasComment(
            "See Month — the pair backs IX_MediaAsset_Flashback.");
        builder.Property(m => m.PairedAssetId).HasComment(
            "Live Photo pairing: the photo points at its video. The video is part of the photo, never a "
            + "memory of its own, and has at most one photo (unique): pairing hands it over, reconciliation "
            + "soft-deletes it with its photo and leaves a lone copy of it alone. Without its video the photo "
            + "is shown as a still photo, so SetNull on delete.");
        builder.Property(m => m.IsLivePhotoVideo).HasComment(
            "Whether the row is a Live Photo's video: set when a photo is paired with it, never cleared, even "
            + "when the photo lets go of it or is purged. Pairing soft-deletes a video its photo lets go of, and "
            + "a flagged video crawled alone follows only its photo, so it is never a memory of its own (ADR 0019).");
        builder.Property(m => m.IsSoftDeleted).HasComment(
            "Set by reconciliation when a complete crawl did not find the file, when its path "
            + "now holds content stored at another path, or when its Live Photo's photo lets go of it. "
            + "Soft rather than hard so the user's interactions survive, and a crawl that finds the "
            + "file again clears it (auto-restore). SoftDeleteReason says which.");
        builder.Property(m => m.SoftDeleteReason).HasConversion<string>().HasComment(
            "Why the row is soft-deleted, a SoftDeleteReason name. Set with IsSoftDeleted and "
            + "cleared with it (CK_MediaAssets_SoftDeleteReason), and shown to the owner in the list of "
            + "soft-deleted assets.");

        // Composite Index for "On This Day" (Optimized for Flashbacks)
        builder.HasIndex(m => new { m.Month, m.Day }).HasDatabaseName("IX_MediaAsset_Flashback");

        // One active asset per (config, hash)
        builder.HasIndex(m => new { m.StorageConfigId, m.ContentHash }, MediaAssetIndexNames.ActiveContentHashUnique)
              .IsUnique()
              .HasFilter(@"""IsSoftDeleted"" = false");

        builder.HasIndex(m => new { m.StorageConfigId, m.ContentHash }, MediaAssetIndexNames.SoftDeletedContentHash)
              .HasFilter(@"""IsSoftDeleted"" = true");

        // Unique Constraint: One file path per storage config
        builder.HasIndex(m => new { m.StorageConfigId, m.FilePath })
              .IsUnique()
              .HasDatabaseName(MediaAssetIndexNames.FilePathUnique);

        builder.HasIndex(m => new { m.StorageConfigId, m.DateCaptured });

        builder.HasIndex(m => m.PairedAssetId)
              .IsUnique()
              .HasDatabaseName(MediaAssetIndexNames.PairedAssetIdUnique);

        // Self-Reference (Paired Asset)
        builder.HasOne(m => m.PairedAsset)
              .WithMany()
              .HasForeignKey(m => m.PairedAssetId)
              .OnDelete(DeleteBehavior.SetNull);

        // N:1 with Burst
        builder.HasOne(m => m.Burst)
              .WithMany(b => b.Assets)
              .HasForeignKey(m => m.BurstId)
              .OnDelete(DeleteBehavior.SetNull); // Keeping the photo if the burst is dissolved

        // Stryker disable once Statement
        builder.HasOne(m => m.StorageConfig)
              .WithMany(s => s.Assets)
              .HasForeignKey(m => m.StorageConfigId);

        // Partial index covering only active (non-deleted) assets
        builder.HasIndex(m => m.IsSoftDeleted)
              .HasFilter(@"""IsSoftDeleted"" = false")
              .HasDatabaseName("IX_MediaAssets_Active");

        // Global Query Filter: Hide soft-deleted files by default
        builder.HasQueryFilter(m => !m.IsSoftDeleted);

        // Enum Conversion
        builder.Property(m => m.MediaType).HasConversion<string>();
    }
}
