using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Worker.Maintenance;
using Anichron.Worker.Settings;
using Anichron.Worker.Work;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Microsoft.Extensions.Options;
using NodaTime;

namespace Anichron.Worker.Tests.Unit.Maintenance;

public sealed class WorkItemRetentionTests
{
    private static readonly Instant Now = Instant.FromUtc(2026, 10, 18, 12, 0);

    private readonly IWorkItemStore store = Substitute.For<IWorkItemStore>();
    private readonly IWorkerPresenceStore presences = Substitute.For<IWorkerPresenceStore>();
    private readonly IClock clock = Substitute.For<IClock>();
    private readonly FakeLogger<WorkItemRetentionHandler> logger = new();

    public WorkItemRetentionTests() => clock.GetCurrentInstant().Returns(Now);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<WorkItemRetentionResult?> RunAsync(WorkerSettings? settings = null)
        => new WorkItemRetentionHandler(store, presences, clock, Options.Create(settings ?? new WorkerSettings()), logger)
            .RunAsync(new WorkItemRetentionPayload(), new WorkRun(Guid.NewGuid(), Substitute.For<IWorkProgress>()), Ct);

    [Fact]
    public async Task RunAsync_ByDefault_DeletesItemsFinishedMoreThanThirtyDaysAgoAsync()
    {
        await RunAsync();

        await store.Received(1).DeleteFinishedBeforeAsync(Instant.FromUtc(2026, 9, 18, 12, 0), Arg.Any<IReadOnlyCollection<WorkKind>>(), Ct);
        await presences.Received(1).DeleteExpiredBeforeAsync(Instant.FromUtc(2026, 9, 18, 12, 0), Ct);
    }

    [Fact]
    public async Task RunAsync_UsesTheConfiguredRetentionAsync()
    {
        await RunAsync(new WorkerSettings { WorkItemRetentionDays = 1.5 });

        await store.Received(1).DeleteFinishedBeforeAsync(Instant.FromUtc(2026, 10, 17, 0, 0), Arg.Any<IReadOnlyCollection<WorkKind>>(), Ct);
        await presences.Received(1).DeleteExpiredBeforeAsync(Instant.FromUtc(2026, 10, 17, 0, 0), Ct);
    }

    [Fact]
    public async Task RunAsync_KeepsTheLatestFinishOfEveryPeriodicKindAsync()
    {
        IReadOnlyCollection<WorkKind>? kept = null;
        store.DeleteFinishedBeforeAsync(Arg.Any<Instant>(), Arg.Do<IReadOnlyCollection<WorkKind>>(k => kept = k), Arg.Any<CancellationToken>())
            .Returns(0);

        await RunAsync();

        kept.Should().BeEquivalentTo(
            [WorkKind.TokenCleanup, WorkKind.WorkItemRetention, WorkKind.Crawl, WorkKind.BurstDetection, WorkKind.CompactPreview]);
    }

    [Fact]
    public async Task RunAsync_ReportsTheDeletedCountAndCutoffAsTheResultAndInTheLogAsync()
    {
        store.DeleteFinishedBeforeAsync(Arg.Any<Instant>(), Arg.Any<IReadOnlyCollection<WorkKind>>(), Arg.Any<CancellationToken>()).Returns(7);
        presences.DeleteExpiredBeforeAsync(Arg.Any<Instant>(), Arg.Any<CancellationToken>()).Returns(2);

        var result = await RunAsync();

        result.Should().Be(new WorkItemRetentionResult(7, Instant.FromUtc(2026, 9, 18, 12, 0), 2));
        logger.Collector.GetSnapshot().Should().ContainSingle()
            .Which.Should().Match<FakeLogRecord>(entry => entry.Level == LogLevel.Information
                && entry.Message == "Deleted 7 finished work item(s) and 2 Worker(s) stopped past retention.");
    }
}
