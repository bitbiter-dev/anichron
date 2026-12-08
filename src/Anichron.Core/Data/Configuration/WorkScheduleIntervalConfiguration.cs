using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Anichron.Core.Data.Configuration;

internal sealed class WorkScheduleIntervalConfiguration : IEntityTypeConfiguration<WorkScheduleInterval>
{
    public void Configure(EntityTypeBuilder<WorkScheduleInterval> builder)
    {
        builder.ToTable(t =>
        {
            t.HasComment(
                "How often each periodic kind runs, one row per kind for every storage config alike. The migration "
                + "seeds the rows; only the API changes an interval, and every Worker reads them at each scheduler tick.");
            t.HasCheckConstraint(
                WorkScheduleIntervalNames.IntervalWithinBounds,
                $@"""IntervalHours"" BETWEEN {WorkScheduleInterval.MinHours} AND {WorkScheduleInterval.MaxHours}");
        });
        builder.HasKey(i => i.Kind);
        builder.Property(i => i.Kind).HasConversion<string>().HasComment("WorkKind, persisted as text, as in WorkItems.Kind.");
        builder.Property(i => i.IntervalHours).HasComment(
            "Whole hours from a schedule's last finish until it is due again. No schedule can be switched off.");
        builder.HasData(
            new WorkScheduleInterval { Kind = WorkKind.Crawl, IntervalHours = 4 },
            new WorkScheduleInterval { Kind = WorkKind.BurstDetection, IntervalHours = 4 },
            new WorkScheduleInterval { Kind = WorkKind.CompactPreview, IntervalHours = 4 },
            new WorkScheduleInterval { Kind = WorkKind.TokenCleanup, IntervalHours = 24 },
            new WorkScheduleInterval { Kind = WorkKind.WorkItemRetention, IntervalHours = 24 });
    }
}
