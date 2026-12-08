using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Worker.Maintenance;
using Anichron.Worker.Settings;
using Anichron.Worker.Work;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Anichron.Tests.Integration.Work;

public sealed class MaintenanceHandlerTests(PostgresServer server)
{
    private static readonly Duration Lease = Duration.FromSeconds(60);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task TokenCleanup_SecondRun_ConvergesAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        await using (var db = work.CreateDbContext())
        {
            var user = new User { Id = Guid.NewGuid(), Username = "mira", Email = "mira@example.com", PasswordHash = "hash" };
            db.Users.Add(user);
            db.RefreshTokens.AddRange(
                new RefreshToken { Id = Guid.NewGuid(), UserId = user.Id, TokenHash = "expired", ExpiresAt = WorkDatabase.Start - Duration.FromDays(1) },
                new RefreshToken { Id = Guid.NewGuid(), UserId = user.Id, TokenHash = "valid", ExpiresAt = WorkDatabase.Start + Duration.FromDays(1) });
            await db.SaveChangesAsync(Ct);
        }

        var first = await RunTokenCleanupAsync(work);
        var second = await RunTokenCleanupAsync(work);

        (first, second).Should().Be((new TokenCleanupResult(1), new TokenCleanupResult(0)));
        await using var check = work.CreateDbContext();
        (await check.RefreshTokens.Select(t => t.TokenHash).ToListAsync(Ct)).Should().Equal("valid");
    }

    [Fact]
    public async Task WorkItemRetention_KeepsScheduleLatestFinish_WhenIntervalExceedsRetentionAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var old = WorkDatabase.Start - Duration.FromDays(31);
        var evenOlder = WorkDatabase.Start - Duration.FromDays(32);

        // unkeyed item (DedupKey == null): deleted
        await work.EnqueueAsync(new UnkeyedPayload(0), Ct);
        var claimedUnkeyed = (await work.Store.ClaimAsync("worker", null, old, Lease, Ct))!;
        await work.Store.SucceedAsync(claimedUnkeyed.Attempt, WorkProgress.None, null, old, Ct);

        // older keyed periodic item (a newer finished item with the same key exists): deleted
        await work.EnqueueAsync(new TokenCleanupPayload(), Ct);
        var claimedOlder = (await work.Store.ClaimAsync("worker", null, evenOlder, Lease, Ct))!;
        await work.Store.SucceedAsync(claimedOlder.Attempt, WorkProgress.None, null, evenOlder, Ct);

        // latest keyed periodic item (TokenCleanup has a WorkScheduleIntervals row, no newer exists): kept
        var latestId = await work.EnqueueAsync(new TokenCleanupPayload(), Ct);
        var claimedLatest = (await work.Store.ClaimAsync("worker", null, old, Lease, Ct))!;
        await work.Store.SucceedAsync(claimedLatest.Attempt, WorkProgress.None, null, old, Ct);

        // keyed non-periodic item (ProxySweep has no WorkScheduleIntervals row): deleted
        await work.EnqueueAsync(new ProxySweepPayload(), Ct);
        var claimedSweep = (await work.Store.ClaimAsync("worker", null, old, Lease, Ct))!;
        await work.Store.SucceedAsync(claimedSweep.Attempt, WorkProgress.None, null, old, Ct);

        var result = await RunRetentionAsync(work);

        var cutoff = WorkDatabase.Start - Duration.FromDays(30);
        result.Should().Be(new WorkItemRetentionResult(3, cutoff, 0));
        (await work.ItemsAsync(Ct)).Select(w => w.Id).Should().Equal(latestId);
        await using var db = work.CreateDbContext();
        var runs = await new EfScheduleRunReader(db).RunsAsync(["token-cleanup"], Ct);
        runs["token-cleanup"].LastFinishedAt.Should().Be(old);
    }

    [Fact]
    public async Task WorkItemRetention_SecondRun_ConvergesAsync()
    {
        var work = await WorkDatabase.CreateAsync(server, Ct);
        var old = WorkDatabase.Start - Duration.FromDays(31);
        await work.EnqueueAsync(new UnkeyedPayload(1), Ct);
        var claimed = (await work.Store.ClaimAsync("worker", null, old, Lease, Ct))!;
        await work.Store.SucceedAsync(claimed.Attempt, WorkProgress.None, null, old, Ct);
        var pending = await work.EnqueueAsync(new UnkeyedPayload(2), Ct);
        await work.Presences.BeatAsync(new WorkerBeat("*@gone", null, old, old + Lease), Ct);
        await work.Presences.BeatAsync(new WorkerBeat("*@recent", null, WorkDatabase.Start, WorkDatabase.Start), Ct);

        var first = await RunRetentionAsync(work);
        var second = await RunRetentionAsync(work);

        var cutoff = WorkDatabase.Start - Duration.FromDays(30);
        (first, second).Should().Be((new WorkItemRetentionResult(1, cutoff, 1), new WorkItemRetentionResult(0, cutoff, 0)));
        (await work.ItemsAsync(Ct)).Select(w => w.Id).Should().Equal(pending);
        await using var check = work.CreateDbContext();
        (await check.WorkerPresences.Select(w => w.Name).ToListAsync(Ct)).Should().Equal("*@recent");
    }

    private static async Task<TokenCleanupResult?> RunTokenCleanupAsync(WorkDatabase work)
    {
        await using var db = work.CreateDbContext();
        return await new TokenCleanupHandler(new EfRefreshTokenRepository(db), work.Clock, NullLogger<TokenCleanupHandler>.Instance)
            .RunAsync(new TokenCleanupPayload(), new WorkRun(Guid.NewGuid(), Substitute.For<IWorkProgress>()), Ct);
    }

    private static Task<WorkItemRetentionResult?> RunRetentionAsync(WorkDatabase work)
        => new WorkItemRetentionHandler(
                work.Store, work.Presences, work.Clock, Options.Create(new WorkerSettings()), NullLogger<WorkItemRetentionHandler>.Instance)
            .RunAsync(new WorkItemRetentionPayload(), new WorkRun(Guid.NewGuid(), Substitute.For<IWorkProgress>()), Ct);
}
