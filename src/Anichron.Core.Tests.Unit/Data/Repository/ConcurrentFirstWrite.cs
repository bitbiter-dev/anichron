using Anichron.Core.Data;
using Anichron.Testing.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Anichron.Core.Tests.Unit.Data.Repository;

/// <summary>Another writer that saves the same row first, so the save it intercepts breaks a unique constraint.</summary>
/// <param name="options">The database both write to.</param>
/// <param name="winnersRow">Makes the row the other writer saves.</param>
/// <param name="constraintName">The constraint the violation names.</param>
/// <param name="losses">How many saves in a row lose.</param>
internal sealed class ConcurrentFirstWrite(
    DbContextOptions<AnichronDbContext> options, Func<object> winnersRow, string constraintName, int losses = 1) : SaveChangesInterceptor
{
    public int Saves { get; private set; }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Saves++;
        if (Saves > losses)
            return result;

        await using var other = new AnichronDbContext(options);
        other.Add(winnersRow());
        await other.SaveChangesAsync(cancellationToken);
        throw DatabaseErrors.UniqueViolation(constraintName);
    }
}
