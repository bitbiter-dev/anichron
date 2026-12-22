using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Anichron.Core.Data.Configuration;

internal sealed class SignInFailureConfiguration : IEntityTypeConfiguration<SignInFailure>
{
    public void Configure(EntityTypeBuilder<SignInFailure> builder)
    {
        builder.ToTable(t => t.HasComment(
                "Sign-in tries per typed name, each counted before its check, whether or not an account has that name. Written only by "
                + "the API, outside SaveChanges; a row is deleted once expired, on success and on a password reset."
            ));
        builder.HasKey(f => f.NameHash);
        builder.Property(f => f.NameHash).HasComment(
            "SHA-256 of the typed name, normalised as sign-in matches it: a fixed-length key whatever was typed, "
            + "never the name in clear.");
        builder.Property(f => f.Failures).HasComment(
            "Tries since the count last started; at SignInTries.Allowed the name is in a cooldown, and a later try is not checked.");
        builder.Property(f => f.ExpiresAt).HasComment(
            "When the count starts again: the idle window after the last try, or the cooldown's end.");
        // The expired-row delete after every try
        builder.HasIndex(f => f.ExpiresAt);
    }
}
