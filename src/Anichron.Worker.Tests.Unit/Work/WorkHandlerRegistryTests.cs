using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Worker.Work;
using Microsoft.Extensions.DependencyInjection;
using NodaTime;

namespace Anichron.Worker.Tests.Unit.Work;

public sealed class WorkHandlerRegistryTests
{
    public sealed record OtherCleanupPayload : IWorkPayload<TokenCleanupResult>
    {
        public static WorkKind Kind => WorkKind.TokenCleanup;
    }

    public sealed record NumberedRetentionPayload(int Number) : IWorkPayload<WorkItemRetentionResult>
    {
        public static WorkKind Kind => WorkKind.WorkItemRetention;
    }

    private static readonly Type[] RealPayloads =
        [
            typeof(TokenCleanupPayload), typeof(WorkItemRetentionPayload), typeof(CrawlPayload), typeof(BurstDetectionPayload),
            typeof(ProxySweepPayload), typeof(ProxyDeletionPayload), typeof(CompactPreviewPayload), typeof(AssetPurgePayload),
        ];

    private static WorkHandlerRegistration[] RealHandlers
        => [
            WorkHandlerRegistration.For<TokenCleanupPayload, TokenCleanupResult>(),
            WorkHandlerRegistration.For<WorkItemRetentionPayload, WorkItemRetentionResult>(),
            WorkHandlerRegistration.For<CrawlPayload, CrawlResult>(),
            WorkHandlerRegistration.For<BurstDetectionPayload, BurstDetectionResult>(),
            WorkHandlerRegistration.For<ProxySweepPayload, ProxySweepResult>(),
            WorkHandlerRegistration.For<ProxyDeletionPayload, ProxyDeletionResult>(),
            WorkHandlerRegistration.For<CompactPreviewPayload, CompactPreviewResult>(),
            WorkHandlerRegistration.For<AssetPurgePayload, AssetPurgeResult>(),
        ];

    private static Action Building(IEnumerable<WorkHandlerRegistration> registrations, params Type[] payloads)
        => () => _ = new WorkHandlerRegistry(registrations, payloads);

    [Fact]
    public void Constructor_OnePayloadAndOneHandlerPerKind_Builds()
        => Building(RealHandlers, RealPayloads).Should().NotThrow();

    [Fact]
    public void Constructor_FromDependencyInjection_ChecksTheCorePayloads()
    {
        var act = () => new WorkHandlerRegistry([WorkHandlerRegistration.For<TokenCleanupPayload, TokenCleanupResult>()]);

        act.Should().Throw<InvalidOperationException>()
            .Which.Message.Should().Be(string.Join(Environment.NewLine,
                "WorkKind.WorkItemRetention needs exactly one handler, found none.",
                "WorkKind.Crawl needs exactly one handler, found none.",
                "WorkKind.BurstDetection needs exactly one handler, found none.",
                "WorkKind.ProxySweep needs exactly one handler, found none.",
                "WorkKind.ProxyDeletion needs exactly one handler, found none.",
                "WorkKind.CompactPreview needs exactly one handler, found none.",
                "WorkKind.AssetPurge needs exactly one handler, found none."));
    }

    [Fact]
    public void Constructor_KindWithoutPayload_FailsNamingIt()
        => Building(RealHandlers, [.. RealPayloads.Where(p => p != typeof(WorkItemRetentionPayload))]).Should().Throw<InvalidOperationException>()
            .WithMessage("WorkKind.WorkItemRetention needs exactly one payload type, found none.");

    [Fact]
    public void Constructor_KindWithTwoPayloads_FailsNamingBoth()
        => Building(RealHandlers, [.. RealPayloads, typeof(OtherCleanupPayload)]).Should().Throw<InvalidOperationException>()
            .WithMessage("WorkKind.TokenCleanup needs exactly one payload type, found TokenCleanupPayload, OtherCleanupPayload.");

    [Fact]
    public void Constructor_KindWithTwoHandlers_FailsNamingThem()
        => Building([.. RealHandlers, WorkHandlerRegistration.For<OtherCleanupPayload, TokenCleanupResult>()], RealPayloads)
            .Should().Throw<InvalidOperationException>()
            .WithMessage("WorkKind.TokenCleanup needs exactly one handler, found TokenCleanupPayload, OtherCleanupPayload.");

    [Fact]
    public void Constructor_HandlerForAnotherPayloadOfTheKind_FailsNamingBoth()
        => Building([WorkHandlerRegistration.For<OtherCleanupPayload, TokenCleanupResult>(), .. RealHandlers[1..]], RealPayloads)
            .Should().Throw<InvalidOperationException>()
            .WithMessage("WorkKind.TokenCleanup's handler takes OtherCleanupPayload, not its payload TokenCleanupPayload.");

    [Fact]
    public void Constructor_SeveralProblems_ReportsEachOnItsOwnLine()
        => Building([], RealPayloads).Should().Throw<InvalidOperationException>()
            .Which.Message.Should().Be(string.Join(Environment.NewLine,
                "WorkKind.TokenCleanup needs exactly one handler, found none.",
                "WorkKind.WorkItemRetention needs exactly one handler, found none.",
                "WorkKind.Crawl needs exactly one handler, found none.",
                "WorkKind.BurstDetection needs exactly one handler, found none.",
                "WorkKind.ProxySweep needs exactly one handler, found none.",
                "WorkKind.ProxyDeletion needs exactly one handler, found none.",
                "WorkKind.CompactPreview needs exactly one handler, found none.",
                "WorkKind.AssetPurge needs exactly one handler, found none."));

    [Fact]
    public async Task RunAsync_DispatchesTheDeserialisedPayloadToTheKindsHandlerAsync()
    {
        var handler = Substitute.For<IWorkHandler<NumberedRetentionPayload, WorkItemRetentionResult>>();
        var progress = Substitute.For<IWorkProgress>();
        using var cts = new CancellationTokenSource();
        var itemId = Guid.NewGuid();
        handler.RunAsync(new NumberedRetentionPayload(7), new WorkRun(itemId, progress), cts.Token).Returns(new WorkItemRetentionResult(4, Instant.FromUtc(2026, 10, 18, 9, 0), 1));
        await using var services = new ServiceCollection().AddSingleton(handler).BuildServiceProvider();
        var registry = new WorkHandlerRegistry(
            [RealHandlers[0], WorkHandlerRegistration.For<NumberedRetentionPayload, WorkItemRetentionResult>(), .. RealHandlers[2..]],
            [.. RealPayloads.Select(p => p == typeof(WorkItemRetentionPayload) ? typeof(NumberedRetentionPayload) : p)]);
        var work = new ClaimedWork(new WorkAttempt(itemId, 1), WorkKind.WorkItemRetention, /*lang=json,strict*/ """{"number":7}""");

        var result = await registry.RunAsync(work, services, progress, cts.Token);

        result.Should().Be(new WorkItemRetentionResult(4, Instant.FromUtc(2026, 10, 18, 9, 0), 1));
    }
}
