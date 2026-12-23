using Anichron.Infrastructure.Configuration;
using Anichron.Infrastructure.Data;
using Npgsql;

namespace Anichron.Tests.Integration.Data;

public sealed class RuntimeRoleTests(PostgresServer server)
{
    private const string InsufficientPrivilege = "42501";

    [Fact]
    public async Task EnsureAsync_AMigratedDatabase_GrantsTheRoleDmlOnEveryTableButTheHistoryAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var (connectionString, role) = await EnsuredAsync("first-password", ct);

        await using var owner = await OpenAsync(connectionString, ct);
        const string tablesSql = "SELECT format('%I', tablename) AS name FROM pg_tables "
            + "WHERE schemaname = 'public' AND tablename <> '__EFMigrationsHistory'";
        var tables = await ListAsync(owner, tablesSql, ct);
        var withoutDml = await ListAsync(owner,
            $"WITH tables AS MATERIALIZED ({tablesSql}) SELECT name FROM tables "
            + "WHERE NOT has_table_privilege(@role, 'public.' || name, 'SELECT, INSERT, UPDATE, DELETE')",
            ct, ("role", role.Username!));

        tables.Should().Contain("\"WorkItems\"");
        withoutDml.Should().BeEmpty();
    }

    [Fact]
    public async Task EnsureAsync_TheRoleConnected_ReadsAndWritesATableAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var (connectionString, role) = await EnsuredAsync("first-password", ct);
        await using var runtime = await OpenAsAsync(connectionString, role, ct);

        await ExecuteAsync(runtime, "UPDATE \"WorkScheduleIntervals\" SET \"Kind\" = \"Kind\"", ct);
        (await ListAsync(runtime, "SELECT count(*)::text FROM \"WorkScheduleIntervals\"", ct)).Should().NotBeEmpty();
    }

    [Theory]
    [InlineData("CREATE TABLE \"Smuggled\" (\"Id\" int)")]
    [InlineData("ALTER TABLE \"Users\" ADD COLUMN \"Smuggled\" int")]
    [InlineData("INSERT INTO \"__EFMigrationsHistory\" VALUES ('29991231000000_Smuggled', '0')")]
    [InlineData("SELECT * FROM \"__EFMigrationsHistory\"")]
    [InlineData("COPY (SELECT 1) TO PROGRAM 'true'")]
    [InlineData("CREATE ROLE smuggled")]
    [InlineData("CREATE SCHEMA smuggled")]
    public async Task EnsureAsync_TheRoleConnected_IsRefusedAsync(string statement)
    {
        var ct = TestContext.Current.CancellationToken;
        var (connectionString, role) = await EnsuredAsync("first-password", ct);
        await using var runtime = await OpenAsAsync(connectionString, role, ct);

        var run = () => ExecuteAsync(runtime, statement, ct);

        (await run.Should().ThrowAsync<PostgresException>()).Which.SqlState.Should().Be(InsufficientPrivilege);
    }

    [Fact]
    public async Task EnsureAsync_TheRoleConnected_HasNoAttributeBeyondLoginAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var (connectionString, role) = await EnsuredAsync("first-password", ct);
        await using var owner = await OpenAsync(connectionString, ct);

        var attributes = await ListAsync(owner,
            "SELECT concat_ws(',', rolsuper, rolcreatedb, rolcreaterole, rolreplication, rolbypassrls, rolcanlogin) "
            + "FROM pg_roles WHERE rolname = @role", ct, ("role", role.Username!));

        attributes.Should().Equal("f,f,f,f,f,t");
    }

    [Fact]
    public async Task EnsureAsync_RunAgainWithAnotherPassword_TheRoleConnectsWithTheNewOneOnlyAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var (connectionString, role) = await EnsuredAsync("first-password", ct);
        await using (var owner = await OpenAsync(connectionString, ct))
            await ExecuteAsync(owner, $"ALTER ROLE \"{role.Username}\" CREATEDB", ct);

        var changed = new RuntimeRoleSettings { Username = role.Username, Password = "second-password" };
        await using (var db = PostgresServer.Context(connectionString))
            await RuntimeRole.EnsureAsync(db.Database, changed, ct);

        await using var runtime = await OpenAsAsync(connectionString, changed, ct);
        (await ListAsync(runtime, "SELECT rolcreatedb::text FROM pg_roles WHERE rolname = current_user", ct)).Should().Equal("false");
        var old = () => OpenAsAsync(connectionString, role, ct);
        await old.Should().ThrowAsync<PostgresException>();
    }

    [Theory]
    [InlineData("ALTER ROLE \"{0}\" SUPERUSER", "is a superuser")]
    [InlineData("CREATE TABLE \"Theirs\" (\"Id\" int); ALTER TABLE \"Theirs\" OWNER TO \"{0}\"", "owns database objects")]
    public async Task ThrowIfPrivilegedAsync_ASuperuserOrOwner_IsRefusedAsync(string statement, string reason)
    {
        var ct = TestContext.Current.CancellationToken;
        var (connectionString, role) = await EnsuredAsync("first-password", ct);
        await using (var owner = await OpenAsync(connectionString, ct))
            await ExecuteAsync(owner, statement.Replace("{0}", role.Username, StringComparison.Ordinal), ct);

        await using var db = PostgresServer.Context(connectionString);
        var check = () => RuntimeRole.ThrowIfPrivilegedAsync(db.Database, role, ct);

        (await check.Should().ThrowAsync<RuntimeRoleSettingsException>()).Which.Message.Should().Contain(reason);
    }

    [Fact]
    public async Task ThrowIfPrivilegedAsync_TheRoleMigrateMadeOrNone_PassesAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var (connectionString, role) = await EnsuredAsync("first-password", ct);
        await using var db = PostgresServer.Context(connectionString);

        var absent = new RuntimeRoleSettings { Username = $"absent_{Guid.NewGuid():N}", Password = "unused" };

        foreach (var settings in new[] { role, absent })
        {
            var check = () => RuntimeRole.ThrowIfPrivilegedAsync(db.Database, settings, ct);
            await check.Should().NotThrowAsync();
        }
    }

    [Fact]
    public async Task EnsureAsync_ANameAndPasswordNeedingQuotes_MakesThatRoleAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var role = new RuntimeRoleSettings
        {
            Username = $"Runtime \"{Guid.NewGuid():N}\"; DROP TABLE x",
            Password = "it's a 'quoted' $$ password",
        };
        var connectionString = await server.CreateMigratedDatabaseAsync(ct);
        await using (var db = PostgresServer.Context(connectionString))
            await RuntimeRole.EnsureAsync(db.Database, role, ct);

        await using var runtime = await OpenAsAsync(connectionString, role, ct);

        (await ListAsync(runtime, "SELECT current_user::text", ct)).Should().Equal(role.Username);
    }

    private async Task<(string ConnectionString, RuntimeRoleSettings Role)> EnsuredAsync(string password, CancellationToken ct)
    {
        var role = new RuntimeRoleSettings { Username = $"runtime_{Guid.NewGuid():N}", Password = password };
        var connectionString = await server.CreateMigratedDatabaseAsync(ct);
        await using var db = PostgresServer.Context(connectionString);
        await RuntimeRole.EnsureAsync(db.Database, role, ct);
        return (connectionString, role);
    }

    private static Task<NpgsqlConnection> OpenAsAsync(string connectionString, RuntimeRoleSettings role, CancellationToken ct)
        => OpenAsync(new NpgsqlConnectionStringBuilder(connectionString)
        {
            Username = role.Username,
            Password = role.Password,
            Pooling = false,
        }.ConnectionString, ct);

    private static async Task<NpgsqlConnection> OpenAsync(string connectionString, CancellationToken ct)
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(ct);
        return connection;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<List<string>> ListAsync(
        NpgsqlConnection connection, string sql, CancellationToken ct, params (string Name, string Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        await using var reader = await command.ExecuteReaderAsync(ct);
        List<string> values = [];
        while (await reader.ReadAsync(ct))
            values.Add(reader.GetString(0));
        return values;
    }
}
