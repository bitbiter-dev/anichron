using Anichron.Testing.Time;
using Anichron.Tools.MarkReady;

namespace Anichron.Tools.Tests.Unit.MarkReady;

public sealed class ReadyMarkerTests : IAsyncDisposable
{
    private const string Title = "Stars survive a deletion";
    private const string MovedBack = "Moved back to `needs-triage`: the Design part is missing.";

    private static readonly DateTimeOffset Before = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Labelled = new(2026, 1, 2, 0, 0, 0, TimeSpan.Zero);

    private readonly Timeline timeline = new();
    private readonly FakeIssues issues = new();
    private readonly ILabelScripts scripts = Substitute.For<ILabelScripts>();
    private readonly StringWriter output = new();
    private readonly StringWriter log = new();

    public ReadyMarkerTests()
    {
        scripts.StateLabelsAsync(Arg.Any<CancellationToken>()).Returns(["needs-triage", "needs-design", "ready-for-agent"]);
        scripts.MissingPartsAsync(Arg.Any<IssueText>(), Arg.Any<CancellationToken>()).Returns([]);
        issues.Labelled.Add([Before]);
        issues.Labelled.Add([Before, Labelled]);
        issues.Runs.Add([Run("completed")]);
    }

    private static TimeSpan Poll => TimeSpan.FromSeconds(5);

    public async ValueTask DisposeAsync()
    {
        await timeline.DisposeAsync();
        await output.DisposeAsync();
        await log.DisposeAsync();
    }

    private static IssueView Issue(IReadOnlyList<string> labels, params string[] comments)
        => new(Title, new IssueText(5, "## Design", labels, comments));

    private static ReadinessRun Run(string status, string title = Title) => new(title, status);

    private Task<int> MarkAsync(int timeoutSeconds = 600, params string[] arguments)
        => Dispatched.RunAsync(
            "mark-ready",
            (seams, ct) => MarkReadyTool.RunAsync(
                arguments.Length == 0 ? ["5"] : arguments,
                new ReadyMarker(issues, scripts, timeline.Clock, new MarkReadySettings(Poll, TimeSpan.FromSeconds(timeoutSeconds)), output, seams.Say),
                ct),
            log,
            timeline.Lifetime);

    private async Task PollOnceAsync()
    {
        await timeline.ExpectAsync(new TimerArmed(Poll));
        timeline.Clock.Advance(Poll);
        await timeline.ExpectAsync(new TimerFired(Poll));
    }

    [Fact]
    public async Task AnIssueTheBotKeeps_EndsReady()
    {
        issues.Views.AddRange([Issue(["bug", "needs-triage"]), Issue(["bug", "ready-for-agent", "alpha"])]);
        issues.Labelled.Insert(1, [Before]);
        issues.Runs.Clear();
        issues.Runs.AddRange([
            [],
            [Run("completed"), Run("in_progress"), Run("queued", "Another issue")],
            [Run("completed"), Run("completed"), Run("queued", "Another issue")],
        ]);

        var marking = MarkAsync(600, "5", "--release", "alpha");
        await PollOnceAsync();
        await PollOnceAsync();
        await PollOnceAsync();

        (await marking).Should().Be(0);
        output.ToString().Should().Be($"#5 is ready-for-agent{Environment.NewLine}");
        log.ToString().Should().Be($"mark-ready: #5 labelled ready-for-agent; waiting for the Issue readiness run{Environment.NewLine}");
        issues.Calls.Should().Equal(
            "view 5",
            "labelled 5 ready-for-agent",
            "edit 5 +ready-for-agent +alpha -needs-triage",
            "labelled 5 ready-for-agent",
            "labelled 5 ready-for-agent",
            $"runs since {Labelled:O}",
            $"runs since {Labelled:O}",
            $"runs since {Labelled:O}",
            "view 5");
    }

    [Fact]
    public async Task TheReadinessCheck_ReadsTheIssueAsIfReady()
    {
        issues.Views.Add(Issue(["needs-triage"], "## Agent Brief"));
        IssueText? asked = null;
        scripts.MissingPartsAsync(Arg.Do<IssueText>(text => asked = text), Arg.Any<CancellationToken>()).Returns([]);

        await MarkAsync();

        asked.Should().BeEquivalentTo(new IssueText(5, "## Design", ["needs-triage", "ready-for-agent"], ["## Agent Brief"]));
    }

    [Fact]
    public async Task AnIssueAlreadyReady_IsUnlabelledFirst_AndLosesItsOtherStates()
    {
        issues.Views.Add(Issue(["needs-design", "ready-for-agent"]));

        (await MarkAsync()).Should().Be(0);

        issues.Calls.Should().ContainInOrder("edit 5 -ready-for-agent", "edit 5 +ready-for-agent -needs-design");
    }

    [Fact]
    public async Task AnIssueTheBotMovesBack_StopsWithItsLastComment()
    {
        issues.Views.AddRange([Issue(["needs-triage"], "an old comment"), Issue(["needs-triage"], "an old comment", MovedBack)]);

        (await MarkAsync()).Should().Be(1);

        log.ToString().Should().EndWith(
            $"mark-ready: the bot moved #5 back; fix the body and run scripts/mark-ready.sh again:{Environment.NewLine}mark-ready: {MovedBack}{Environment.NewLine}");
        output.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task AnIssueMovedBackWithoutAComment_StopsAllTheSame()
    {
        issues.Views.AddRange([Issue(["needs-triage"]), Issue(["needs-triage"])]);

        (await MarkAsync()).Should().Be(1);

        log.ToString().Should().Contain("mark-ready: the bot moved #5 back");
    }

    [Fact]
    public async Task AMissingPart_StopsBeforeAnyLabelChanges()
    {
        issues.Views.Add(Issue(["needs-triage"]));
        scripts.MissingPartsAsync(Arg.Any<IssueText>(), Arg.Any<CancellationToken>()).Returns(["First caller: missing", "Design: missing"]);

        (await MarkAsync()).Should().Be(1);

        log.ToString().Should().Be(string.Join(
            Environment.NewLine,
            "mark-ready: #5 is missing parts, so no label changed:",
            "mark-ready: - First caller: missing",
            "mark-ready: - Design: missing",
            ""));
        issues.Calls.Should().Equal("view 5");
    }

    [Fact]
    public async Task ALabelEventThatNeverAppears_StopsAtTheTimeout()
    {
        issues.Views.Add(Issue(["needs-triage"]));
        issues.Labelled.RemoveAt(1);

        var marking = MarkAsync(10);
        await PollOnceAsync();
        await PollOnceAsync();

        (await marking).Should().Be(1);
        log.ToString().Should().EndWith($"mark-ready: #5's ready-for-agent label event never appeared; check the issue before reporting it ready{Environment.NewLine}");
        issues.Calls.Should().NotContain(call => call.StartsWith("runs", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("queued")]
    [InlineData(null)]
    public async Task ARunThatNeverFinishes_StopsAtTheTimeout(string? status)
    {
        issues.Views.Add(Issue(["needs-triage"]));
        issues.Runs.Clear();
        issues.Runs.Add(status is null ? [Run("completed", "Another issue")] : [Run(status)]);

        var marking = MarkAsync(10);
        await PollOnceAsync();
        await PollOnceAsync();

        (await marking).Should().Be(1);
        log.ToString().Should().EndWith($"mark-ready: no Issue readiness run on #5 finished; check the issue before reporting it ready{Environment.NewLine}");
        issues.Calls.Should().HaveCount(7).And.ContainSingle(call => call == "view 5");
    }

    [Theory]
    [InlineData]
    [InlineData("five")]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("5", "--release")]
    [InlineData("5", "--label", "alpha")]
    [InlineData("5", "--release", "alpha", "beta")]
    public async Task AnyOtherArguments_AreAUsageError(params string[] arguments)
    {
        var run = Dispatched.RunAsync(
            "mark-ready",
            (seams, ct) => MarkReadyTool.RunAsync(
                arguments,
                new ReadyMarker(issues, scripts, timeline.Clock, MarkReadySettings.Default, output, seams.Say),
                ct),
            log,
            timeline.Lifetime);

        (await run).Should().Be(2);
        log.ToString().Should().Be($"mark-ready: usage: scripts/mark-ready.sh <issue> [--release <label>]{Environment.NewLine}");
        issues.Calls.Should().BeEmpty();
    }

    [Fact]
    public void TheDefaultWaits_PollEveryFiveSecondsForTenMinutes()
        => MarkReadySettings.Default.Should().Be(new MarkReadySettings(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(10)));
}
