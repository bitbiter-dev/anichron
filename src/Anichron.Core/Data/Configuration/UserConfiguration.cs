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
            "Set with every temporary password. Every protected route then answers 403 except the handful "
            + "needed to change it.");
        builder.Property(u => u.SecurityStamp).HasDefaultValueSql("gen_random_uuid()").IsConcurrencyToken().HasComment(
            "An access token is accepted only while it carries this value. Renewed by every sign-out and every change "
            + "to the password, admin or disabled state, which refuses every token issued before. A concurrency token, "
            + "so two renewals cannot overwrite each other.");
        builder.Property(u => u.StoryOpeningEnabled).HasDefaultValue(true).HasSentinel(true).HasComment(
            "Whether a story tapped on Home pops out of its thumbnail and shrinks back into it; off, it fades. "
            + "The UI also fades under reduced motion.");
        builder.Property(u => u.StoryReactionsEnabled).HasDefaultValue(true).HasSentinel(true).HasComment(
            "Whether starring, liking and hiding a memory play their flourishes, and hide waits for its own; "
            + "off, only the colour changes and hide acts at once. The UI also skips them under reduced motion.");
        builder.Property(u => u.StoryYearChangeEnabled).HasComment(
            "Whether the story pushes the next year group in when it moves to another year; off, it cuts. "
            + "The UI also cuts under reduced motion.");
        builder.Property(u => u.Language).HasMaxLength(User.LanguageMaxLength).HasComment(
            "A language tag, checked only for shape. Null follows the browser. The UI owns the list "
            + "of languages and treats a tag it cannot show as null.");
        builder.OwnsOne(u => u.Glass, glass =>
        {
            glass.Property(g => g.Blur).HasComment(
                "The backdrop blur of the UI's glass, in px. Null in both Glass columns follows the UI's default.");
            glass.Property(g => g.Opacity).HasColumnType("numeric(3,2)").HasComment(
                "The opacity of the UI's glass surfaces. Null in both Glass columns follows the UI's default.");
        });

        builder.Property(u => u.Username)
              .HasConversion(v => IdentityNormalizer.Normalize(v), v => v)
              .HasComment(identityNormalizedComment);
        builder.Property(u => u.Email)
              .HasConversion(v => IdentityNormalizer.Normalize(v), v => v)
              .HasComment(identityNormalizedComment);

        builder.HasIndex(u => u.Username).IsUnique().HasDatabaseName(UserIndexNames.UsernameUnique);
        builder.HasIndex(u => u.Email).IsUnique().HasDatabaseName(UserIndexNames.EmailUnique);
    }
}
