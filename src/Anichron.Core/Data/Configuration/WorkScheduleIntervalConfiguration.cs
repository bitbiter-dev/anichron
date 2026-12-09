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
                "How often each periodic kind runs, one row per kind for every storage config alike. The migrate command "
                + "inserts a missing row with the kind's default and keeps a stored one; only the API changes an interval, "
                + "and every Worker reads them at each scheduler tick.");
            t.HasCheckConstraint(
                WorkScheduleIntervalNames.IntervalWithinBounds,
                $@"""IntervalHours"" BETWEEN {WorkScheduleInterval.MinHours} AND {WorkScheduleInterval.MaxHours}");
        });
        builder.HasKey(i => i.Kind);
        builder.Property(i => i.Kind).HasConversion<string>().HasComment("WorkKind, persisted as text, as in WorkItems.Kind.");
        builder.Property(i => i.IntervalHours).HasComment(
            "Whole hours from a schedule's last finish until it is due again. No schedule can be switched off.");
    }
}
