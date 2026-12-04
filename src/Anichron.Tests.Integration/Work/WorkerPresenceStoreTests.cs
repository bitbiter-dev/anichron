using Anichron.Core.Domain;
using Anichron.Worker.Work;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Tests.Integration.Work;

public sealed class WorkerPresenceStoreTests(PostgresServer server)
{
    private static readonly Instant Start = WorkDatabase.Start;
    private static readonly Guid Mira = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Alice = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Instant At(int seconds) => Start + Duration.FromSeconds(seconds);

    private async Task<WorkDatabase> DatabaseAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        await using var db = work.CreateDbContext();
        db.Users.AddRange(
            new User { Id = Mira, Username = "mira", Email = "mira@example.com", PasswordHash = "hash" },
            new User { Id = Alice, Username = "alice", Email = "alice@example.com", PasswordHash = "hash" });
        await db.SaveChangesAsync(Ct);
        return work;
    }

    private static async Task<List<WorkerPresence>> RowsAsync(WorkDatabase work)
    {
        await using var db = work.CreateDbContext();
        return await db.WorkerPresences.OrderBy(w => w.Name).ToListAsync(Ct);
    }

    [Fact]
    public async Task BeatAsync_FirstBeat_RecordsTheWorkerAsync()
    {
        var work = await DatabaseAsync();

        await work.Presences.BeatAsync(new WorkerBeat("mira@host", Mira, At(0), At(5), At(65)), Ct);

        (await RowsAsync(work)).Should().BeEquivalentTo([
            new WorkerPresence { Name = "mira@host", UserId = Mira, StartedAt = At(0), LastSeenAt = At(5), ExpiresAt = At(65) },
        ]);
    }

    [Fact]
    public async Task BeatAsync_LaterBeat_ReplacesEverythingTheWorkersRowHeldAndNoOtherAsync()
    {
        var work = await DatabaseAsync();
        await work.Presences.BeatAsync(new WorkerBeat("one@host", Mira, At(0), At(5), At(65)), Ct);
        await work.Presences.BeatAsync(new WorkerBeat("two@host", null, At(0), At(5), At(65)), Ct);

        await work.Presences.BeatAsync(new WorkerBeat("one@host", Alice, At(100), At(105), At(165)), Ct);

        (await RowsAsync(work)).Should().BeEquivalentTo([
            new WorkerPresence { Name = "one@host", UserId = Alice, StartedAt = At(100), LastSeenAt = At(105), ExpiresAt = At(165) },
            new WorkerPresence { Name = "two@host", UserId = null, StartedAt = At(0), LastSeenAt = At(5), ExpiresAt = At(65) },
        ]);
    }

    [Fact]
    public async Task BeatAsync_ToAllUsers_ClearsTheServedUserAsync()
    {
        var work = await DatabaseAsync();
        await work.Presences.BeatAsync(new WorkerBeat("w@host", Mira, At(0), At(5), At(65)), Ct);

        await work.Presences.BeatAsync(new WorkerBeat("w@host", null, At(0), At(10), At(70)), Ct);

        (await RowsAsync(work)).Should().ContainSingle().Which.UserId.Should().BeNull();
    }

    [Fact]
    public async Task StopAsync_EndsTheWorkersLeaseAtTheStopAndKeepsTheRestAsync()
    {
        var work = await DatabaseAsync();
        await work.Presences.BeatAsync(new WorkerBeat("one@host", Mira, At(0), At(5), At(65)), Ct);
        await work.Presences.BeatAsync(new WorkerBeat("two@host", Alice, At(0), At(5), At(65)), Ct);

        await work.Presences.StopAsync("one@host", At(20), Ct);

        (await RowsAsync(work)).Should().BeEquivalentTo([
            new WorkerPresence { Name = "one@host", UserId = Mira, StartedAt = At(0), LastSeenAt = At(20), ExpiresAt = At(20) },
            new WorkerPresence { Name = "two@host", UserId = Alice, StartedAt = At(0), LastSeenAt = At(5), ExpiresAt = At(65) },
        ]);
    }

    [Fact]
    public async Task DeleteExpiredBeforeAsync_ForgetsOnlyWorkersExpiredBeforeTheCutoffAsync()
    {
        var work = await DatabaseAsync();
        await work.Presences.BeatAsync(new WorkerBeat("early@host", null, At(0), At(0), At(9)), Ct);
        await work.Presences.BeatAsync(new WorkerBeat("at@host", null, At(0), At(0), At(10)), Ct);
        await work.Presences.BeatAsync(new WorkerBeat("late@host", null, At(0), At(0), At(11)), Ct);

        var forgotten = await work.Presences.DeleteExpiredBeforeAsync(At(10), Ct);

        forgotten.Should().Be(1);
        (await RowsAsync(work)).Select(w => w.Name).Should().Equal("at@host", "late@host");
    }

    [Fact]
    public async Task DeletingTheServedUser_DeletesTheWorkersRowAsync()
    {
        var work = await DatabaseAsync();
        await work.Presences.BeatAsync(new WorkerBeat("mira@host", Mira, At(0), At(5), At(65)), Ct);
        await work.Presences.BeatAsync(new WorkerBeat("alice@host", Alice, At(0), At(5), At(65)), Ct);

        await using (var db = work.CreateDbContext())
            await db.Users.Where(u => u.Id == Mira).ExecuteDeleteAsync(Ct);

        (await RowsAsync(work)).Select(w => w.Name).Should().Equal("alice@host");
    }
}
