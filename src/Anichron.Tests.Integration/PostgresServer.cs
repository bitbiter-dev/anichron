using Anichron.API.Infrastructure;
using Anichron.Core.Data;
using Anichron.Infrastructure.Configuration;
using Anichron.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(Anichron.Tests.Integration.PostgresServer))]

namespace Anichron.Tests.Integration;

public sealed class PostgresServer : IAsyncLifetime
{
    public const string Image = "postgres:17-alpine";

    private readonly PostgreSqlContainer container = new PostgreSqlBuilder(Image)
        .WithCommand("-c", "max_connections=500")
        .Build();

    public async ValueTask InitializeAsync() => await container.StartAsync();

    public ValueTask DisposeAsync() => container.DisposeAsync();

    public async Task<string> CreateDatabaseAsync(CancellationToken ct)
    {
        var name = $"test_{Guid.NewGuid():N}";
        await using (var connection = new NpgsqlConnection(container.GetConnectionString()))
        {
            await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand();
            command.CommandText = $"CREATE DATABASE \"{name}\"";
            await command.ExecuteNonQueryAsync(ct);
        }

        return new NpgsqlConnectionStringBuilder(container.GetConnectionString()) { Database = name }.ConnectionString;
    }

    public async Task<string> CreateMigratedDatabaseAsync(CancellationToken ct)
    {
        var owner = await CreateMigratedDatabaseAsOwnerAsync(ct);
        var role = new RuntimeRoleSettings { Username = $"runtime_{Guid.NewGuid():N}", Password = "runtime" };
        await using var db = Context(owner);
        await RuntimeRole.EnsureAsync(db.Database, role, ct);
        return new NpgsqlConnectionStringBuilder(ConnectionStringAs(role, owner)) { Pooling = true }.ConnectionString;
    }

    public async Task<string> CreateMigratedDatabaseAsOwnerAsync(CancellationToken ct)
    {
        var connectionString = new NpgsqlConnectionStringBuilder(await CreateDatabaseAsync(ct)) { Pooling = false }.ConnectionString;
        await using var db = Context(connectionString);
        await DatabaseStartupExtensions.MigrateDatabaseAsync(db, ct);
        return connectionString;
    }

    public string AsOwner(string connectionString)
        => new NpgsqlConnectionStringBuilder(container.GetConnectionString())
        {
            Database = new NpgsqlConnectionStringBuilder(connectionString).Database,
            Pooling = false,
        }.ConnectionString;

    public static string ConnectionStringAs(RuntimeRoleSettings role, string connectionString)
        => new NpgsqlConnectionStringBuilder(connectionString)
        {
            Username = role.Username,
            Password = role.Password,
        }.ConnectionString;

    public static AnichronDbContext Context(string connectionString)
        => new(new DbContextOptionsBuilder<AnichronDbContext>()
            .UseAnichronNpgsql(connectionString)
            .Options);
}
