using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Anichron.Core.Data.Configuration;

internal sealed class MetadataConfiguration : IEntityTypeConfiguration<Metadata>
{
    public void Configure(EntityTypeBuilder<Metadata> builder)
    {
        builder.ToTable(t => t.HasComment(
                "What a file records in its EXIF, XMP, IPTC, QuickTime or AVI metadata, 1:1 with MediaAsset and "
                + "keyed by it — there is no separate Id. Populated by MetadataExtractionMiddleware; every field "
                + "is best-effort, because a file may record none of it."
            ));
        builder.OwnsOne(m => m.Description, description => description.Property(d => d.Orientation)
              .HasDefaultValue(ExifOrientation.Upright)
              .ValueGeneratedNever()
              .HasComment(
                  "EXIF orientation value, 1-8 (1 = upright, also used when absent or invalid): "
                  + "from the container's irot and imir for a HEIC, composed in the order its ipma lists them, "
                  + "the video track's rotation for a video, "
                  + "and the EXIF tag otherwise. Kept as an EXIF value because 5 and 7 combine a "
                  + "rotation with a mirror and cannot be expressed as degrees; a reader converts, "
                  + "and for 5-8 swaps Width/Height. Proxies are already upright and a video's "
                  + "player applies its own rotation, so rotate neither by it."));
        builder.Property(m => m.Blurhash).HasComment(
            "BlurHash placeholder string (4x3 components), computed by the Worker from the "
            + "upright image. Kept here rather than as a proxy file so a response needs no disk "
            + "read for it. A video's is computed from its poster. Null for assets ingested "
            + "before the column existed, which are not backfilled.");
        builder.HasKey(m => m.AssetId);

        // 1:1 with MediaAsset
        // Stryker disable once Statement
        builder.HasOne(m => m.Asset)
              .WithOne(a => a.Metadata)
              .HasForeignKey<Metadata>(m => m.AssetId)
              .OnDelete(DeleteBehavior.Cascade);
        builder.HasQueryFilter(e => !e.Asset.IsSoftDeleted);
    }
}
