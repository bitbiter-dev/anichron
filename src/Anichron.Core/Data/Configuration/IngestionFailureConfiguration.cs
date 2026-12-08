using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Anichron.Core.Data.Configuration;

internal sealed class IngestionFailureConfiguration : IEntityTypeConfiguration<IngestionFailure>
{
    public void Configure(EntityTypeBuilder<IngestionFailure> builder)
    {
        builder.ToTable(t => t.HasComment(
                "A file of a storage config whose ingestion failed on its last attempted crawl. Written only "
                + "by the Worker's crawl, once per crawl: a success or a complete walk that no longer finds "
                + "the file deletes the row. The API never reads it, since its paths are media data."
            ));
        builder.Property(f => f.FilePath).HasComment(
            "The item's primary path relative to the storage config root, as MediaAssets.FilePath: a Live "
            + "Photo's photo.");
        builder.Property(f => f.Fingerprint).HasComment(
            "Length and last-write time of each of the item's files, taken before the failed attempt read "
            + "them. A crawl that sees another fingerprint tries the file at once.");
        builder.Property(f => f.Failures).HasComment(
            "Consecutive crawls whose attempt failed on this fingerprint; a changed fingerprint starts again at 1.");
        builder.Property(f => f.Reason).HasMaxLength(IngestionFailure.ReasonMaxLength).HasComment(
            "The last failure's exception type and message, truncated.");
        builder.Property(f => f.RetryAfter).HasComment(
            "A crawl before this time skips the file while its fingerprint holds. The delay doubles with "
            + "each failure, up to Worker:IngestionRetryMaxDays.");

        builder.HasKey(f => new { f.StorageConfigId, f.FilePath });

        builder.HasOne<UserStorageConfig>()
              .WithMany()
              .HasForeignKey(f => f.StorageConfigId)
              .OnDelete(DeleteBehavior.Cascade);
    }
}
