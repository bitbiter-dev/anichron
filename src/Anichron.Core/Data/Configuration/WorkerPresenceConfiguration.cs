using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Anichron.Core.Data.Configuration;

internal sealed class WorkerPresenceConfiguration : IEntityTypeConfiguration<WorkerPresence>
{
    public void Configure(EntityTypeBuilder<WorkerPresence> builder)
    {
        builder.ToTable(t => t.HasComment(
                "A Worker and the users it serves, refreshed on every poll. Written only by the Worker; "
                + "the API reads it. WorkItemRetention deletes a row expired for longer than the retention."
            ));
        builder.HasKey(w => w.Name);
        builder.Property(w => w.Name).HasComment(
            "The Worker's claimant name, as in WorkItems.ClaimedBy: its user, or * for every user, at its host.");
        builder.Property(w => w.UserId).HasComment(
            "The user whose storage configs the Worker serves; null for every user's. Deleting the user "
            + "deletes the row: the Worker's beats then fail, it still claims unscoped items until it stops, "
            + "and it refuses to start again.");
        builder.Property(w => w.LastSeenAt).HasComment("The Worker's last beat, or its graceful stop.");
        builder.Property(w => w.ExpiresAt).HasComment(
            "The Worker counts as running until then: a lease past its last beat, or its graceful stop.");
        builder.Property(w => w.AbandonedKind).HasConversion<string>().HasComment(
            "WorkKind, as text, of the item the Worker stopped for at LastSeenAt because the item did not stop "
            + "within the cancel grace; null otherwise. A snapshot, so it outlives the item. The next beat clears it.");
        builder.Property(w => w.AbandonedOwnerName).HasComment(
            "The username owning that item's storage config, a snapshot taken at the stop; null for an unscoped "
            + "item or none. The next beat clears it.");
        builder.Property(w => w.ShortOfSpaceFreeBytes).HasComment(
            "The proxy disk's free bytes at the last beat, while no more than this Worker's reserve was free; null "
            + "while there is enough, or when the measurement failed. Only the Worker knows its reserve, so it "
            + "applies the rule and the API reads the outcome. Read only while the Worker runs.");

        builder.HasOne<User>()
              .WithMany()
              .HasForeignKey(w => w.UserId)
              .OnDelete(DeleteBehavior.Cascade);
    }
}
