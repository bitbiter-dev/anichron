using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Anichron.Core.Data.Configuration;

internal sealed class WorkItemConfiguration : IEntityTypeConfiguration<WorkItem>
{
    public void Configure(EntityTypeBuilder<WorkItem> builder)
    {
        builder.ToTable(t => t.HasComment(
                "Durable work for the Worker, scheduled by Workers or requested by an admin. "
                + "Only IWorkQueue inserts rows; the API's only other writes are an admin's cancel and "
                + "a storage config's stop, and every other state change belongs to the Worker's executor. "
                + "Delivery is at least once, so handlers start from scratch and converge."
            ));
        builder.Property(w => w.Kind).HasConversion<string>().HasComment(
            "WorkKind, persisted as text. Picks the payload type and the handler through the "
            + "registry, never through a switch.");
        builder.Property(w => w.Payload).HasColumnType("jsonb").HasComment(
            "The kind's IWorkPayload, serialised with System.Text.Json and NodaTime settings.");
        builder.Property(w => w.DedupKey).HasComment(
            "Opt-in coalescing. While an item with this key is Queued, enqueueing the same key "
            + "returns that item instead of adding a second; the partial unique index enforces it.");
        builder.Property(w => w.StorageConfigId).HasComment(
            "The storage config the work belongs to, or null for unscoped work. A per-user Worker "
            + "claims only its user's configs and unscoped work; deleting the config deletes its items. "
            + "At most one item per config is Running, across all Workers, so two attempts never touch "
            + "one config's files at once: the claim passes over a busy config, and a partial unique "
            + "index rejects a racing second claim.");
        builder.Property(w => w.RequestedBy).HasComment(
            "The user who asked for the work: an admin, or the owner of the assets a purge forgets; null when a Worker's scheduler enqueued it.");
        builder.Property(w => w.Status).HasConversion<string>().HasComment(
            "Queued, Running, Succeeded, Failed or Cancelled, persisted as text.");
        builder.Property(w => w.Attempt).HasComment(
            "Incremented by every claim. Every write a Worker makes while running an item is "
            + "fenced by (Id, Attempt), so an attempt that lost its lease changes nothing.");
        builder.Property(w => w.Stalls).HasComment(
            "Lease expiries, counted by lease recovery. A graceful shutdown hands the item back "
            + "without counting one; the item fails as stalled once the limit is reached.");
        builder.Property(w => w.ClaimedBy).HasComment(
            "The claiming Worker's name from WorkerName.Of: its user, or * for every user, at its host. "
            + "Matches WorkerPresences.Name, which names the Worker's current item.");
        builder.Property(w => w.LeaseUntil).HasComment(
            "Extended by every heartbeat. A Running item past it belongs to a dead or paused "
            + "Worker and goes back to the queue.");
        builder.Property(w => w.UpdatedAt).HasComment(
            "Moves on every insert, claim and transition, and on a heartbeat only when the progress "
            + "snapshot changed, so a reader can ask what changed since a point in time.");
        builder.Property(w => w.CancelRequestedAt).HasComment(
            "When an admin asked to cancel the item. A Queued item is cancelled at once; a Running "
            + "one keeps running until the Worker's next heartbeat reads this and cancels its handler. "
            + "A requested item is never queued again: release and lease recovery end it Cancelled. "
            + "A cancelled periodic item counts as that run, so the next one follows a full interval later.");
        builder.Property(w => w.ProgressTotal).HasComment(
            "With ProgressDone, the latest progress snapshot (done, optional total), overwritten by "
            + "each heartbeat; no history is kept.");
        builder.Property(w => w.Result).HasColumnType("jsonb").HasComment(
            "The handler's results summary, written when the item succeeds, or when it is "
            + "cancelled after its handler returned one; a Cancelled item's results are partial.");

        const string queued = $@"""{nameof(WorkItem.Status)}"" = '{nameof(WorkItemStatus.Queued)}'";
        const string running = $@"""{nameof(WorkItem.Status)}"" = '{nameof(WorkItemStatus.Running)}'";

        builder.HasIndex(w => w.RequestedAt)
              .HasFilter(queued)
              .HasDatabaseName("ix_workitems_claim");
        builder.HasIndex(w => w.DedupKey)
              .IsUnique()
              .HasFilter($@"{queued} AND ""{nameof(WorkItem.DedupKey)}"" IS NOT NULL")
              .HasDatabaseName(WorkItemIndexNames.QueuedDedupKeyUnique);
        builder.HasIndex(w => w.StorageConfigId);
        builder.HasIndex(w => w.StorageConfigId, WorkItemIndexNames.RunningStorageConfigUnique)
              .IsUnique()
              .HasFilter($@"{running} AND ""{nameof(WorkItem.StorageConfigId)}"" IS NOT NULL");
        builder.HasIndex(w => w.LeaseUntil)
              .HasFilter(running)
              .HasDatabaseName("ix_workitems_lease");
        builder.HasIndex(w => w.UpdatedAt);

        builder.HasOne<UserStorageConfig>()
              .WithMany()
              .HasForeignKey(w => w.StorageConfigId)
              .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<User>()
              .WithMany()
              .HasForeignKey(w => w.RequestedBy)
              .OnDelete(DeleteBehavior.SetNull);
    }
}
