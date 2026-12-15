using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Anichron.Core.Data.Configuration;

internal sealed class LibraryVisitConfiguration : IEntityTypeConfiguration<LibraryVisit>
{
    public void Configure(EntityTypeBuilder<LibraryVisit> builder)
    {
        builder.ToTable(t => t.HasComment(
                "When the user last opened a list of their library. Settings badges the list when a row "
                + "arrived after it (MediaAssets.ArrivedAt). Written by the API; deleted with the user."
            ));
        builder.HasKey(v => new { v.UserId, v.List }).HasName(LibraryVisitKeyNames.OnePerUserAndList);
        builder.Property(v => v.UserId).HasComment("The user who opened the list; a visit is never shared between users.");
        builder.Property(v => v.List).HasConversion<string>().HasComment("The list opened, a LibraryList name.");
        builder.Property(v => v.VisitedAt).HasComment(
            "When the user last opened the list; each opening moves it to the server's now.");

        builder.HasOne<User>()
              .WithMany()
              .HasForeignKey(v => v.UserId)
              .OnDelete(DeleteBehavior.Cascade);
    }
}
