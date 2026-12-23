using Anichron.Testing.Time;
using Npgsql;

namespace Anichron.Tests.Integration.Work;

/// <summary>Holds matching writes to work items at an advisory lock until it is opened, to force one interleaving.</summary>
internal sealed class WorkGate : IAsyncDisposable
{
    public const string Claimant = "held";

    private const string Claims = $"""BEFORE UPDATE ON "WorkItems" FOR EACH ROW WHEN (NEW."ClaimedBy" = '{Claimant}')""";
    private const string Inserts = """BEFORE INSERT ON "WorkItems" FOR EACH ROW""";

    private static int gates;

    private readonly NpgsqlConnection connection;

    private WorkGate(NpgsqlConnection connection) => this.connection = connection;

    public int Backend => connection.ProcessID;

    public static Task<WorkGate> HoldingClaimsAsync(PostgresServer server, WorkDatabase work, CancellationToken ct)
        => HoldingAsync(server, work, Claims, ct);

    public static Task<WorkGate> HoldingInsertsAsync(PostgresServer server, WorkDatabase work, CancellationToken ct)
        => HoldingAsync(server, work, Inserts, ct);

    /// <summary>Holds the writes that fire a row trigger declared as given, such as <c>BEFORE DELETE ON "WorkItems" FOR EACH ROW</c>.</summary>
    /// <param name="server">The test server.</param>
    /// <param name="work">The test's database.</param>
    /// <param name="writes">The trigger's timing, event, table and condition.</param>
    /// <param name="ct">Cancels the setup.</param>
    public static async Task<WorkGate> HoldingAsync(
        PostgresServer server, WorkDatabase work, string writes, CancellationToken ct)
    {
        var connection = new NpgsqlConnection(server.AsOwner(work.ConnectionString));
        var gate = new WorkGate(connection);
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
        var pid = await PollAsync(blocker, () => blocked.IsCompleted, ct);
        return pid ?? throw new InvalidOperationException(
            $"The operation ended without being blocked by backend {blocker}.", blocked.Exception);
    }

    /// <summary>The backend running the operation once it is blocked by the blocker, or null when it ends unblocked.</summary>
    /// <param name="blocker">The blocking backend.</param>
    /// <param name="blocked">The operation.</param>
    /// <param name="ct">Cancels the wait.</param>
    public Task<int?> BlockedOrDoneAsync(int blocker, Task blocked, CancellationToken ct)
        => PollAsync(blocker, () => blocked.IsCompleted, ct);

    private async Task<int?> PollAsync(int blocker, Func<bool> done, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Timeline.DefaultSilenceLimit);
        await using var command = new NpgsqlCommand(
            "SELECT pid FROM pg_stat_activity WHERE datname = current_database() AND @blocker = ANY(pg_blocking_pids(pid))",
            connection);
        command.Parameters.AddWithValue(nameof(blocker), blocker);
        while (!done())
        {
            if (await command.ExecuteScalarAsync(limit.Token) is int pid)
                return pid;
        }

        return null;
    }

    public async Task OpenAsync(CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("SELECT pg_advisory_unlock(1)", connection);
        await command.ExecuteNonQueryAsync(ct);
    }

    public ValueTask DisposeAsync() => connection.DisposeAsync();
}
