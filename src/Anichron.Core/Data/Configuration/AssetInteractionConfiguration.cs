using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Anichron.Core.Data.Configuration;

internal sealed class AssetInteractionConfiguration : IEntityTypeConfiguration<AssetInteraction>
{
    public void Configure(EntityTypeBuilder<AssetInteraction> builder)
    {
        builder.ToTable(t => t.HasComment(
                "Per-user state for one asset. Never shared between users: two people looking at "
                + "the same file each get their own row. Drives flashback weighting — hidden "
                + "excludes, starred always includes and sorts first, liked raises DisplayWeight."
            ));
        builder.Property(i => i.HiddenAt).HasComment(
            "When the user last hid the asset; NULL while it is shown. Orders the user's hidden memories, "
            + "newest first.");
        builder.HasIndex(i => new { i.UserId, i.AssetId }).IsUnique().HasDatabaseName(InteractionIndexNames.OnePerUserAndAsset);
        // Stryker disable once Statement
        builder.HasOne(i => i.Asset)
              .WithMany(m => m.Interactions)
              .HasForeignKey(i => i.AssetId);
        // Stryker disable once Statement
        builder.HasOne(i => i.User)
              .WithMany(u => u.Interactions)
              .HasForeignKey(i => i.UserId);
        builder.HasQueryFilter(i => !i.Asset.IsSoftDeleted);
    }
}
