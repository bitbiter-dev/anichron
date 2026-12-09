using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Anichron.Core.Data.Configuration;

internal sealed class UserStorageConfigConfiguration : IEntityTypeConfiguration<UserStorageConfig>
{
    public void Configure(EntityTypeBuilder<UserStorageConfig> builder)
    {
        builder.ToTable(t =>
        {
            t.HasComment(
                "A storage root assigned to one user. This is the boundary that scopes assets to a "
                + "user and lets several Workers each monitor a separate config.");
            t.HasCheckConstraint(StorageConfigIndexNames.RemovingIsDisabled, @"NOT ""IsRemoving"" OR ""IsDisabled""");
        });
        builder.Property(s => s.RootPath).HasComment(
            "GLOBALLY unique, not per user: a path cannot be assigned to two configs across "
            + "all users. Two users indexing the same directory would duplicate every asset "
            + "and let one user's config removal cascade away the other's rows.");
        builder.Property(s => s.IsDisabled).HasComment(
            "Switched off by an admin: its assets show to no one, it is not crawled and no work is queued for it, "
            + "but every row is kept until it is enabled again.");
        builder.Property(s => s.IsRemoving).HasComment(
            "An admin removed it while its work was running. The row is deleted, cascading, once no item of it runs.");

        // Stryker disable once Statement
        builder.HasIndex(s => s.UserId);
        builder.HasIndex(s => s.RootPath).IsUnique().HasDatabaseName(StorageConfigIndexNames.RootPathUnique);

        // 1:N with MediaAsset
        // Stryker disable once Statement
        builder.HasMany(s => s.Assets)
              .WithOne(a => a.StorageConfig)
              .HasForeignKey(a => a.StorageConfigId);
    }
}
