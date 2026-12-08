using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Anichron.Core.Data.Configuration;

internal sealed class BurstCheckConfiguration : IEntityTypeConfiguration<BurstCheck>
{
    public void Configure(EntityTypeBuilder<BurstCheck> builder)
    {
        builder.ToTable(t => t.HasComment(
                "One row per photo burst detection has checked; no row means unchecked. Owned by the "
                + "BurstDetection work item, which reads the original once when it checks a photo. "
                + "A file edited in place loses its row, so it is checked again."
            ));
        builder.Property(c => c.IsCandidate).HasComment(
            "The photo has an EXIF capture time, a camera make and model, and a thumbnail; only "
            + "candidates are grouped. False also when the original could not be read.");
        builder.Property(c => c.CameraBurstId).HasComment(
            "Apple's BurstUUID from the original's maker note: photos of one storage config "
            + "sharing it form one burst. Null when the camera wrote none.");
        builder.HasKey(c => c.AssetId);

        builder.HasOne(c => c.Asset)
              .WithOne()
              .HasForeignKey<BurstCheck>(c => c.AssetId)
              .OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(c => c.CameraBurstId);
        builder.HasQueryFilter(c => !c.Asset.IsSoftDeleted);
    }
}
