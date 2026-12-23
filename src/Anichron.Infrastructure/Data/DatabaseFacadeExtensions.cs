using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace Anichron.Infrastructure.Data;

public static class DatabaseFacadeExtensions
{
    /// <summary>Migrates the database, one process at a time.</summary>
    /// <param name="database">A database connected as its owner.</param>
    /// <param name="ct">Cancels the migration.</param>
    /// <param name="maxAttempts">How often the lock is tried, a second apart.</param>
    /// <param name="then">A last step under the same lock.</param>
    public static async Task MigrateWithAdvisoryLockAsync(
        this DatabaseFacade database, CancellationToken ct, int maxAttempts = 30, Func<CancellationToken, Task>? then = null)
    {
        // Explicitly hold the connection open so that all operations — acquire lock,
        // migrate, release lock — run on the same PostgreSQL session. Session-level advisory
        // locks are tied to the session; a different connection would see a different lock.
        await database.OpenConnectionAsync(ct);
        try
        {
            var advisoryLock = new PostgresAdvisoryLock(database.GetDbConnection());
            await new AdvisoryLockMigrator(advisoryLock, TimeProvider.System, maxAttempts)
                .RunAsync(
                    async token =>
                    {
                        UnknownMigrationsException.ThrowIfAny(
                            await database.GetAppliedMigrationsAsync(token), database.GetMigrations());
                        await database.MigrateAsync(token);
                        if (then is not null)
                            await then(token);
                    },
                    ct);
        }
        finally
        {
            await database.CloseConnectionAsync();
        }
    }

    // S2077 flags the two interpolated pg_advisory_lock command texts below as SQL built by
    // string formatting. There is no injection surface: the only interpolated value is
    // PostgresConstants.MigrationAdvisoryLockId, a `const long` fixed at compile time, and no
    // caller can influence it. The rule matches the interpolation PATTERN, not a reachable taint
    // path, so this is a false positive rather than a finding to fix.
    //
    // Suppressed at the class rather than in .editorconfig so the justification travels with the
    // code a reader is looking at. It became an ERROR rather than a warning when
    // SonarAnalyzer.CSharp went 10.25 → 10.34 under TreatWarningsAsErrors.
    //
    // 📌 Parameterising both commands would remove the suppression and is worth doing on its own
    // merits — but it is a behaviour change, and this is a dependency-bump PR.
    [SuppressMessage(
        "Major Code Smell",
        "S2077:Formatting SQL queries is security-sensitive",
        Justification = "Interpolates only a compile-time const; no caller-controlled input reaches this SQL.")]
    private sealed class PostgresAdvisoryLock(DbConnection connection) : IAdvisoryLock
    {
        public async Task<bool> TryAcquireAsync(CancellationToken ct)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT pg_try_advisory_lock({PostgresConstants.MigrationAdvisoryLockId})";
            return (bool)(await command.ExecuteScalarAsync(ct))!;
        }

        public async Task ReleaseAsync(CancellationToken ct)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"SELECT pg_advisory_unlock({PostgresConstants.MigrationAdvisoryLockId})";
            await command.ExecuteNonQueryAsync(ct);
        }
    }
}
