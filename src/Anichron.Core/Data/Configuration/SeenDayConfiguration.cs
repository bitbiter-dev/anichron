using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Anichron.Core.Data.Configuration;

internal sealed class SeenDayConfiguration : IEntityTypeConfiguration<SeenDay>
{
    public void Configure(EntityTypeBuilder<SeenDay> builder)
    {
        builder.ToTable(t => t.HasComment(
                "A calendar date whose On This Day the user played as a story up to its last memory. Written "
                + "by the API when the story reaches that memory, never unset or pruned; deleted with the user."
            ));
        builder.HasKey(s => new { s.UserId, s.Date }).HasName(SeenDayKeyNames.OnePerUserAndDate);
        builder.Property(s => s.UserId).HasComment("The user who saw the day; seen is never shared between users.");
        builder.Property(s => s.Date).HasComment(
            "The day seen, the year included: the same day and month next year starts unseen.");
        builder.Property(s => s.SeenAt).HasComment(
            "When the story first reached the day's last memory; a later watch keeps it.");

        builder.HasOne<User>()
              .WithMany()
              .HasForeignKey(s => s.UserId)
              .OnDelete(DeleteBehavior.Cascade);
    }
}
