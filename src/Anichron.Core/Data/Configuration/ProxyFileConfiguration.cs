using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Anichron.Core.Data.Configuration;

internal sealed class ProxyFileConfiguration : IEntityTypeConfiguration<ProxyFile>
{
    public void Configure(EntityTypeBuilder<ProxyFile> builder)
    {
        builder.ToTable(t => t.HasComment(
                "One row per generated artefact on the local SSD. An asset has several, but at "
                + "most one per ProxyType, so of two attempts racing to add the same proxy only one "
                + "row lands. Written only by ProxyStagingWriter, at the moment the file reaches "
                + "its final name."
            ));
        builder.Property(p => p.ProxyPath).HasComment(
            "Path relative to the proxy root, sharded by CONTENT rather than by ingestion "
            + "attempt so a retry overwrites its own debris instead of stranding it. "
            + "IProxyDirectoryStrategy is the single place that rule lives.");
        builder.Property(p => p.ProxyType).HasComment(
            "Thumbnail, WebVideo, FullPreview or CompactPreview, persisted as text. The BlurHash placeholder "
            + "is not a proxy: it is the Metadata.Blurhash column.");

        builder.HasIndex(p => new { p.AssetId, p.ProxyType })
              .IsUnique()
              .HasDatabaseName(ProxyFileIndexNames.OnePerAssetAndType);
        builder.HasIndex(p => p.ProxyPath)
              .HasOperators("text_pattern_ops")
              .HasDatabaseName(ProxyFileIndexNames.ProxyPath);
        builder.Property(p => p.ProxyType).HasConversion<string>();
        // Stryker disable once Statement
        builder.HasOne(p => p.Asset)
              .WithMany(m => m.ProxyFiles)
              .HasForeignKey(p => p.AssetId)
              .OnDelete(DeleteBehavior.Cascade);
        builder.HasQueryFilter(e => !e.Asset.IsSoftDeleted);
    }
}
