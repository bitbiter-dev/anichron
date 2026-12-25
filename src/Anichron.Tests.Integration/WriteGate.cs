using Anichron.Testing.Time;
using Npgsql;

namespace Anichron.Tests.Integration;

/// <summary>Holds matching writes at an advisory lock until it is opened, to force one interleaving.</summary>
internal sealed class WriteGate : IAsyncDisposable
{
    public const string Claimant = "held";

    private const string Claims = $"""BEFORE UPDATE ON "WorkItems" FOR EACH ROW WHEN (NEW."ClaimedBy" = '{Claimant}')""";
    private const string Inserts = """BEFORE INSERT ON "WorkItems" FOR EACH ROW""";

    private static int gates;

    private readonly NpgsqlConnection connection;

    private WriteGate(NpgsqlConnection connection) => this.connection = connection;

    public int Backend => connection.ProcessID;

    public static Task<WriteGate> HoldingClaimsAsync(PostgresServer server, string connectionString, CancellationToken ct)
        => HoldingAsync(server, connectionString, Claims, ct);

    public static Task<WriteGate> HoldingInsertsAsync(PostgresServer server, string connectionString, CancellationToken ct)
        => HoldingAsync(server, connectionString, Inserts, ct);

    /// <summary>Holds the writes that fire a row trigger declared as given, such as <c>BEFORE DELETE ON "WorkItems" FOR EACH ROW</c>.</summary>
    /// <param name="server">The test server.</param>
    /// <param name="connectionString">The test's database.</param>
    /// <param name="writes">The trigger's timing, event, table and condition.</param>
    /// <param name="ct">Cancels the setup.</param>
    public static async Task<WriteGate> HoldingAsync(
        PostgresServer server, string connectionString, string writes, CancellationToken ct)
    {
        var connection = new NpgsqlConnection(server.AsOwner(connectionString));
        var gate = new WriteGate(connection);
        var name = $"gate_{Interlocked.Increment(ref gates)}";
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT pg_advisory_lock(1);
            CREATE OR REPLACE FUNCTION wait_at_gate() RETURNS trigger LANGUAGE plpgsql AS
            $$ BEGIN PERFORM pg_advisory_xact_lock_shared(1); RETURN COALESCE(NEW, OLD); END $$;
            CREATE TRIGGER {name} {writes} EXECUTE FUNCTION wait_at_gate();
            """;
        await command.ExecuteNonQueryAsync(ct);
        return gate;
    }

    public async Task<int> BlockedByAsync(int blocker, Task blocked, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Timeline.DefaultSilenceLimit);
        await using var command = new NpgsqlCommand(
            "SELECT pid FROM pg_stat_activity WHERE datname = current_database() AND @blocker = ANY(pg_blocking_pids(pid))",
            connection);
        command.Parameters.AddWithValue(nameof(blocker), blocker);
        while (!blocked.IsCompleted)
        {
            if (await command.ExecuteScalarAsync(limit.Token) is int pid)
                return pid;
        }

        throw new InvalidOperationException(
            $"The operation ended without being blocked by backend {blocker}.", blocked.Exception);
    }

    public async Task OpenAsync(CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("SELECT pg_advisory_unlock(1)", connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    public ValueTask DisposeAsync() => connection.DisposeAsync();
}
