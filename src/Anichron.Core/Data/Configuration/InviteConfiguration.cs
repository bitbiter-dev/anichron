using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Anichron.Core.Data.Configuration;

internal sealed class InviteConfiguration : IEntityTypeConfiguration<Invite>
{
    public void Configure(EntityTypeBuilder<Invite> builder)
    {
        builder.ToTable(t => t.HasComment(
                "Admin-issued registration tokens. Registration requires one; the first user "
                + "(bootstrap admin) is exempt. Redemption is a read-then-write race, which is "
                + "why this is the only table carrying a concurrency token."
            ));
        builder.Property(i => i.TokenHash).HasComment(
            "Hash, never the token itself. 44 chars — base64 of a 32-byte value.");

        builder.HasIndex(i => i.TokenHash).IsUnique();
        builder.Property(i => i.TokenHash).HasMaxLength(44);

        // xmin is a Postgres system column incremented on every UPDATE.
        // Npgsql recognises the "xmin" column name and excludes it from migrations.
        builder.Property<uint>("xmin")
              .HasColumnName("xmin")
              .ValueGeneratedOnAddOrUpdate()
              .IsConcurrencyToken();

        builder.HasOne(i => i.CreatedBy)
              .WithMany()
              .HasForeignKey(i => i.CreatedByUserId)
              .OnDelete(DeleteBehavior.SetNull);

        builder.HasOne(i => i.UsedBy)
              .WithMany()
              .HasForeignKey(i => i.UsedByUserId)
              .OnDelete(DeleteBehavior.SetNull);
    }
}
