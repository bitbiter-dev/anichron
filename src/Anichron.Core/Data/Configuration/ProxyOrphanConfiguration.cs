using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Anichron.Core.Data.Configuration;

internal sealed class ProxyOrphanConfiguration : IEntityTypeConfiguration<ProxyOrphan>
{
    public void Configure(EntityTypeBuilder<ProxyOrphan> builder)
    {
        builder.ToTable(t => t.HasComment(
                "A file under the proxy root that a ProxySweep found unreferenced by any ProxyFiles row, "
                + "soft-deleted assets' included, and last written more than an hour before the scan. "
                + "Written only by the Worker; the API reads it. Nothing is deleted until an admin asks, "
                + "and a ProxyDeletion re-checks each file before it removes it."
            ));
        builder.Property(o => o.SweepId).HasComment(
            "The ProxySweep work item that found the file; retention of the item purges its report.");
        builder.Property(o => o.ProxyPath).HasComment(
            "Path relative to the proxy root, compared as is with ProxyFiles.ProxyPath.");
        builder.Property(o => o.StorageConfigId).HasComment(
            "The storage config named by the file's directory, read through IProxyDirectoryStrategy; "
            + "null when the path names none. No foreign key: the config may be gone already, or go later.");
        builder.Property(o => o.SizeBytes).HasComment(
            "Size at the scan. A deletion skips the file when its size has changed since.");
        builder.Property(o => o.LastWriteTime).HasComment(
            "Last write time at the scan, truncated to microseconds. A deletion skips the file when it "
            + "has changed since.");
        builder.Property(o => o.DeletionOutcome).HasConversion<string>().HasComment(
            "Deleted, SkippedReferenced, SkippedChanged, Missing or Failed, persisted as text; null until "
            + "a deletion processed the file. A processed orphan is never processed again.");

        builder.HasIndex(o => new { o.SweepId, o.ProxyPath })
              .IsUnique()
              .HasDatabaseName(ProxyOrphanIndexNames.OnePerSweepAndPath);

        builder.HasOne<WorkItem>()
              .WithMany()
              .HasForeignKey(o => o.SweepId)
              .OnDelete(DeleteBehavior.Cascade);
    }
}
