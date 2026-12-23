using Anichron.Testing.Time;
using Npgsql;

namespace Anichron.Tests.Integration.Work;

/// <summary>Holds matching writes to work items at an advisory lock until it is opened, to force one interleaving.</summary>
internal sealed class WorkGate : IAsyncDisposable
{
    public const string Claimant = "held";

    private const string Claims = $"""BEFORE UPDATE ON "WorkItems" FOR EACH ROW WHEN (NEW."ClaimedBy" = '{Claimant}')""";
    private const string Inserts = """BEFORE INSERT ON "WorkItems" FOR EACH ROW""";

    private readonly NpgsqlConnection connection;

    private WorkGate(NpgsqlConnection connection) => this.connection = connection;

    public int Backend => connection.ProcessID;

    public static Task<WorkGate> HoldingClaimsAsync(PostgresServer server, WorkDatabase work, CancellationToken ct)
        => CloseAsync(server, work, Claims, ct);

    public static Task<WorkGate> HoldingInsertsAsync(PostgresServer server, WorkDatabase work, CancellationToken ct)
        => CloseAsync(server, work, Inserts, ct);

    private static async Task<WorkGate> CloseAsync(
        PostgresServer server, WorkDatabase work, string writes, CancellationToken ct)
    {
        var connection = new NpgsqlConnection(server.AsOwner(work.ConnectionString));
        var gate = new WorkGate(connection);
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = $"""
            SELECT pg_advisory_lock(1);
            CREATE FUNCTION wait_at_gate() RETURNS trigger LANGUAGE plpgsql AS
            $$ BEGIN PERFORM pg_advisory_xact_lock_shared(1); RETURN NEW; END $$;
            CREATE TRIGGER gate {writes} EXECUTE FUNCTION wait_at_gate();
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
