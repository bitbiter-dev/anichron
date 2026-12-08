using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Anichron.Core.Data.Configuration;

internal sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    private const string identityNormalizedComment =
        "Always stored trimmed and lowercased: an EF value converter applies "
        + "IdentityNormalizer.Normalize on every write and to every equality comparison against "
        + "this column, so the case-sensitive unique index cannot hold two spellings of one name.";

    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable(t => t.HasComment(
                "Owns storage configs and interactions. All identity writes happen in the API; "
                + "the Worker only reads."
            ));
        builder.Property(u => u.PasswordHash).HasComment(
            "Argon2id. The parameters live with the hasher, not here, so rotating them does "
            + "not require a migration.");
        builder.Property(u => u.MustChangePassword).HasComment(
            "Set by an admin reset. Every protected route then answers 403 except the handful "
            + "needed to change it.");
        builder.Property(u => u.StoryYearTransitionEnabled).HasComment(
            "Whether to show an animated year number overlay when the story viewer moves to a different year group.");
        builder.Property(u => u.Language).HasMaxLength(User.LanguageMaxLength).HasComment(
            "A language tag, checked only for shape. Null follows the browser. The UI owns the list "
            + "of languages and treats a tag it cannot show as null.");

        builder.Property(u => u.Username)
              .HasConversion(v => IdentityNormalizer.Normalize(v), v => v)
              .HasComment(identityNormalizedComment);
        builder.Property(u => u.Email)
              .HasConversion(v => IdentityNormalizer.Normalize(v), v => v)
              .HasComment(identityNormalizedComment);

        builder.HasIndex(u => u.Username).IsUnique().HasDatabaseName(UserIndexNames.UsernameUnique);
        builder.HasIndex(u => u.Email).IsUnique().HasDatabaseName(UserIndexNames.EmailUnique);

        // 1:N with StorageConfig
        // Stryker disable once Statement
        builder.HasMany(u => u.StorageConfigs)
              .WithOne(s => s.User)
              .HasForeignKey(s => s.UserId);

        // 1:N with Interactions
        // Stryker disable once Statement
        builder.HasMany(u => u.Interactions)
              .WithOne(i => i.User)
              .HasForeignKey(i => i.UserId);
    }
}
