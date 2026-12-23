using Anichron.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Anichron.Tests.Integration.Data;

public sealed class MigrateWithAdvisoryLockTests(PostgresServer server)
{
    [Fact]
    public async Task MigrateWithAdvisoryLockAsync_TwoConcurrentMigrators_BothCompleteAndApplyEachMigrationOnceAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString = await server.CreateDatabaseAsync(ct);
        await using var first = PostgresServer.Context(connectionString);
        await using var second = PostgresServer.Context(connectionString);

        await Task.WhenAll(
            first.Database.MigrateWithAdvisoryLockAsync(ct),
            second.Database.MigrateWithAdvisoryLockAsync(ct));

        await using var check = PostgresServer.Context(connectionString);
        var history = await check.Database
            .SqlQueryRaw<string>("SELECT \"MigrationId\" AS \"Value\" FROM \"__EFMigrationsHistory\" ORDER BY \"MigrationId\"")
            .ToListAsync(ct);
        history.Should().NotBeEmpty().And.Equal(check.Database.GetMigrations());
    }

    [Fact]
    public async Task MigrateWithAdvisoryLockAsync_Finished_ReleasesTheLockAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString = await server.CreateDatabaseAsync(ct);
        await using (var db = PostgresServer.Context(connectionString))
            await db.Database.MigrateWithAdvisoryLockAsync(ct);

        await using var other = await OpenAsync(connectionString, ct);

        (await TryLockAsync(other, ct)).Should().BeTrue();
    }

    [Fact]
    public async Task MigrateWithAdvisoryLockAsync_ALastStep_RunsOnTheMigratedDatabaseUnderTheLockAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString = await server.CreateDatabaseAsync(ct);
        await using var db = PostgresServer.Context(connectionString);
        await using var other = await OpenAsync(connectionString, ct);
        IEnumerable<string> pending = ["not run"];
        bool? free = null;

        await db.Database.MigrateWithAdvisoryLockAsync(ct, then: async token =>
        {
            pending = await db.Database.GetPendingMigrationsAsync(token);
            free = await TryLockAsync(other, token);
        });

        pending.Should().BeEmpty();
        free.Should().BeFalse();
    }

    [Fact]
    public async Task MigrateWithAdvisoryLockAsync_LockHeldElsewhere_GivesUpWithoutMigratingAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString = await server.CreateDatabaseAsync(ct);
        await using var holder = await OpenAsync(connectionString, ct);
        (await TryLockAsync(holder, ct)).Should().BeTrue();

        await using var db = PostgresServer.Context(connectionString);
        var migrate = () => db.Database.MigrateWithAdvisoryLockAsync(ct, maxAttempts: 1);

        await migrate.Should().ThrowAsync<TimeoutException>();
        (await db.Database.GetAppliedMigrationsAsync(ct)).Should().BeEmpty();
    }

    [Fact]
    public async Task MigrateWithAdvisoryLockAsync_HistoryHoldsAnIdTheImageDoesNotKnow_RefusesNamingItAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString = await server.CreateMigratedDatabaseAsOwnerAsync(ct);
        await using (var connection = await OpenAsync(connectionString, ct))
            await RecordAsync(connection, "29991231000000_FromANewerImage", ct);

        await using var db = PostgresServer.Context(connectionString);
        var migrate = () => db.Database.MigrateWithAdvisoryLockAsync(ct);

        (await migrate.Should().ThrowAsync<UnknownMigrationsException>())
            .Which.Message.Should().Contain(": 29991231000000_FromANewerImage. ");
    }

    [Fact]
    public async Task MigrateWithAdvisoryLockAsync_HistoryOfThePreBaselineChain_RefusesWithoutCreatingATableAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var connectionString = await server.CreateDatabaseAsync(ct);
        await using var connection = await OpenAsync(connectionString, ct);
        await using var create = new NpgsqlCommand(
            "CREATE TABLE \"__EFMigrationsHistory\" (\"MigrationId\" varchar(150) PRIMARY KEY, \"ProductVersion\" varchar(32) NOT NULL)",
            connection);
        await create.ExecuteNonQueryAsync(ct);
        await RecordAsync(connection, "20260511154104_InitialSchema", ct);

        await using var db = PostgresServer.Context(connectionString);
        var migrate = () => db.Database.MigrateWithAdvisoryLockAsync(ct);

        await migrate.Should().ThrowAsync<UnknownMigrationsException>();
        await using var tables = new NpgsqlCommand(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = 'public'", connection);
        await using var reader = await tables.ExecuteReaderAsync(ct);
        var names = new List<string>();
        while (await reader.ReadAsync(ct))
            names.Add(reader.GetString(0));
        names.Should().Equal("__EFMigrationsHistory");
    }

    private static async Task RecordAsync(NpgsqlConnection connection, string migrationId, CancellationToken ct)
    {
        await using var insert = new NpgsqlCommand(
            "INSERT INTO \"__EFMigrationsHistory\" VALUES (@id, '11.0.1')", connection);
        insert.Parameters.AddWithValue("id", migrationId);
        await insert.ExecuteNonQueryAsync(ct);
    }

    private static async Task<NpgsqlConnection> OpenAsync(string connectionString, CancellationToken ct)
    {
        var connection = new NpgsqlConnection(
            new NpgsqlConnectionStringBuilder(connectionString) { Pooling = false }.ConnectionString);
        await connection.OpenAsync(ct);
        return connection;
    }

    private static async Task<bool> TryLockAsync(NpgsqlConnection connection, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("SELECT pg_try_advisory_lock(@id)", connection);
        command.Parameters.AddWithValue("id", PostgresConstants.MigrationAdvisoryLockId);
        return (bool)(await command.ExecuteScalarAsync(ct))!;
    }
}
