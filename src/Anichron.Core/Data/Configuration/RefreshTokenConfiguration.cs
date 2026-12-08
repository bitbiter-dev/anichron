using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Anichron.Core.Data.Configuration;

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> builder)
    {
        builder.ToTable(t => t.HasComment(
                "Issued and revoked by the API; expired rows are swept by the Worker's "
                + "TokenCleanup work item. One of the few tables both services touch."
            ));
        builder.Property(r => r.TokenHash).HasComment(
            "Hash, never the token itself — a database disclosure must not hand out usable "
            + "sessions.");

        builder.Property(r => r.ReplacedById).HasComment(
            "The token this one was rotated into. Presenting this token shortly after RevokedAt, "
            + "while that one is still active, is a lost refresh response, not theft: the "
            + "successor is rotated in its place (ADR 0017 sets the window).");

        builder.HasIndex(r => r.TokenHash).IsUnique();
        builder.HasIndex(r => new { r.UserId, r.ExpiresAt });

        builder.HasOne(r => r.ReplacedBy)
              .WithOne()
              .HasForeignKey<RefreshToken>(r => r.ReplacedById)
              .OnDelete(DeleteBehavior.SetNull);

        // Stryker disable once Statement
        builder.HasOne(r => r.User)
              .WithMany(u => u.RefreshTokens)
              .HasForeignKey(r => r.UserId)
              .OnDelete(DeleteBehavior.Cascade);
    }
}
