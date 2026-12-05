using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Data.Repository;

/// <summary>
/// Marks a calendar date seen for the caller. A date already seen keeps its first <see cref="SeenDay.SeenAt"/>, and
/// losing the first-write race to another device counts as success.
/// </summary>
public interface ISeenDayWriter
{
    Task MarkSeenAsync(Guid userId, LocalDate date, CancellationToken ct);
}

public sealed class EfSeenDayWriter(AnichronDbContext db, TimeProvider time) : ISeenDayWriter
{
    public async Task MarkSeenAsync(Guid userId, LocalDate date, CancellationToken ct)
    {
        if (await db.SeenDays.AnyAsync(s => s.UserId == userId && s.Date == date, ct))
            return;

        db.SeenDays.Add(new SeenDay { UserId = userId, Date = date, SeenAt = Instant.FromDateTimeOffset(time.GetUtcNow()) });
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(SeenDayKeyNames.OnePerUserAndDate))
        {
            db.ChangeTracker.Clear();
        }
    }
}
