using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Anichron.Core.Data.Configuration;

internal sealed class BurstConfiguration : IEntityTypeConfiguration<Burst>
{
    public void Configure(EntityTypeBuilder<Burst> builder)
    {
        builder.ToTable(t => t.HasComment(
                "Groups photos of one storage config taken moments apart, so a flashback shows one "
                + "memory rather than nine near-identical frames. Written only by the Worker's "
                + "BurstDetection work item, which also repairs bursts: one left with fewer than two "
                + "active members is deleted, and so is one with no members at all."
            ));
        builder.Property(b => b.PrimaryAssetId).HasComment(
            "The stored cover, the earliest member. SetNull on delete, so deleting the cover's row "
            + "(a storage config removal cascading to its assets) cannot fail on the burst; the "
            + "next BurstDetection run picks a new cover or deletes the burst.");

        builder.HasOne(b => b.PrimaryAsset)
            .WithMany()
            .HasForeignKey(b => b.PrimaryAssetId)
            .OnDelete(DeleteBehavior.SetNull);
        builder.HasQueryFilter(b => b.PrimaryAssetId == null || !b.PrimaryAsset!.IsSoftDeleted);
    }
}
