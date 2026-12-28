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
    private int exitCode;

    public ReadyMarkerTests()
    {
        scripts.StateLabelsAsync(Arg.Any<CancellationToken>()).Returns(["needs-triage", "needs-design", "ready-for-agent"]);
        scripts.MissingPartsAsync(Arg.Any<IssueText>(), Arg.Any<CancellationToken>()).Returns([]);
        issues.Labelled.Add([Before]);
        issues.Labelled.Add([Before, Labelled]);
        issues.Runs.Add([Run("completed", "success")]);
    }

    private static TimeSpan Poll => TimeSpan.FromSeconds(5);

    public async ValueTask DisposeAsync()
    {
        await timeline.DisposeAsync();
        await output.DisposeAsync();
        await log.DisposeAsync();
    }

    private static IssueView Issue(IReadOnlyList<string> labels, params IssueViewComment[] comments)
        => new(5, "https://github.com/o/r/issues/5", "mira", Title, "## Design", labels, comments);

    private static ReadinessRun Run(string status, string? conclusion, string title = Title) => new(title, status, conclusion);

    private Task<int> MarkAsync(IReadOnlyList<string>? arguments = null)
    {
        StartMarking(arguments);
        return EndedAsync();
    }

    private void StartMarking(IReadOnlyList<string>? arguments = null, int timeoutSeconds = 600)
    {
        timeline.Watch(RunAsync());

        async Task RunAsync() => exitCode = await Dispatched.RunAsync(
            "mark-ready",
            (seams, ct) => MarkReadyTool.RunAsync(
                arguments ?? ["5"],
                new ReadyMarker(issues, scripts, timeline.Clock, new MarkReadySettings(Poll, TimeSpan.FromSeconds(timeoutSeconds)), output, seams.Say),
                ct),
            log,
            timeline.Lifetime);
    }

    /// <summary>The exit code of the marking, which must end next: one that polls on fails here at once.</summary>
    private async Task<int> EndedAsync()
    {
        await timeline.ExpectAsync(new Finished(TaskStatus.RanToCompletion));
        return exitCode;
    }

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
            [Run("completed", "success"), Run("in_progress", null), Run("queued", null, "Another issue")],
            [Run("completed", "success"), Run("completed", "success"), Run("queued", null, "Another issue")],
        ]);

        StartMarking(["5", "--release", "alpha"]);
        await PollOnceAsync();
        await PollOnceAsync();
        await PollOnceAsync();

        (await EndedAsync()).Should().Be(0);
        output.ToString().Should().Be($"#5 is ready-for-agent{Environment.NewLine}");
        log.ToString().Should().Be($"mark-ready: #5 labelled ready-for-agent; waiting for the Issue readiness run{Environment.NewLine}");
        issues.Calls.Should().Equal(
            "view 5",
            "exists alpha",
            "labelled 5 ready-for-agent",
            "edit 5 +ready-for-agent +alpha -needs-triage",
            "labelled 5 ready-for-agent",
            "labelled 5 ready-for-agent",
            $"runs since {Labelled:O}",
            $"runs since {Labelled:O}",
            $"runs since {Labelled:O}",
            "view 5");
    }

    [Theory]
    [InlineData("skipped")]
    [InlineData("cancelled")]
    public async Task ARunThatCheckedNothing_IsPassedOver_SoTheWaitGoesOn(string conclusion)
    {
        issues.Views.AddRange([Issue(["needs-triage"]), Issue(["ready-for-agent"])]);
        issues.Runs.Clear();
        issues.Runs.AddRange([[Run("completed", conclusion)], [Run("completed", conclusion), Run("completed", "success")]]);

        StartMarking();
        await PollOnceAsync();

        (await EndedAsync()).Should().Be(0);
        issues.Calls.Count(call => call.StartsWith("runs", StringComparison.Ordinal)).Should().Be(2);
    }

    [Theory]
    [InlineData("failure")]
    [InlineData("timed_out")]
    public async Task ARunThatFails_Stops(string conclusion)
    {
        issues.Views.Add(Issue(["needs-triage"]));
        issues.Runs.Clear();
        issues.Runs.Add([Run("completed", "success"), Run("completed", conclusion), Run("completed", "skipped")]);

        (await MarkAsync()).Should().Be(1);

        log.ToString().Should().EndWith($"mark-ready: an Issue readiness run on #5 ended {conclusion}; check the issue before reporting it ready{Environment.NewLine}");
        issues.Calls.Should().ContainSingle(call => call == "view 5");
    }

    [Fact]
    public async Task TheReadinessCheck_ReadsTheIssueAsIfReady()
    {
        issues.Views.Add(Issue(["needs-triage"], new IssueViewComment("mira", true, "## Agent Brief"), new IssueViewComment("someone", false, "## Agent Brief\n\nAnother.")));
        IssueText? asked = null;
        scripts.MissingPartsAsync(Arg.Do<IssueText>(text => asked = text), Arg.Any<CancellationToken>()).Returns([]);

        await MarkAsync();

        asked.Should().BeEquivalentTo(new IssueText(5, "https://github.com/o/r/issues/5", "mira", "## Design", ["needs-triage", "ready-for-agent"], ["## Agent Brief"]));
    }

    [Fact]
    public async Task AnIssueAlreadyReady_IsUnlabelledFirst_AndLosesItsOtherStates()
    {
        issues.Views.Add(Issue(["needs-design", "ready-for-agent"]));

        (await MarkAsync()).Should().Be(0);

        issues.Calls.Should().ContainInOrder("edit 5 -ready-for-agent", "edit 5 +ready-for-agent -needs-design");
    }

    [Fact]
    public async Task AReleaseLabelTheRepositoryLacks_StopsBeforeAnyLabelChanges()
    {
        issues.Views.Add(Issue(["ready-for-agent"]));

        (await MarkAsync(["5", "--release", "alhpa"])).Should().Be(1);

        log.ToString().Should().Be($"mark-ready: the repository has no label alhpa, so no label of #5 changed{Environment.NewLine}");
        issues.Calls.Should().Equal("view 5", "exists alhpa");
    }

    [Fact]
    public async Task ARelabelThatFails_PutsReadyBack_EvenAfterASignal()
    {
        issues.Views.Add(Issue(["needs-design", "ready-for-agent"]));
        issues.Edits.Enqueue(null);
        issues.Edits.Enqueue(new GitHubException("issue edit", "HTTP 502", unreachable: true));

        (await MarkAsync()).Should().Be(1);

        log.ToString().Should().Be($"mark-ready: gh issue edit failed: HTTP 502{Environment.NewLine}");
        issues.Calls.Should().EndWith(["edit 5 -ready-for-agent", "edit 5 +ready-for-agent -needs-design", "edit 5 +ready-for-agent"]);
        issues.EditSignals.Should().HaveCount(3);
        issues.EditSignals[^1].CanBeCanceled.Should().BeFalse();
    }

    [Fact]
    public async Task ReadyIsPutBack_WhenTakingItOffFails()
    {
        issues.Views.Add(Issue(["ready-for-agent"]));
        issues.Edits.Enqueue(new GitHubException("issue edit", "HTTP 502", unreachable: true));

        (await MarkAsync()).Should().Be(1);

        log.ToString().Should().Be($"mark-ready: gh issue edit failed: HTTP 502{Environment.NewLine}");
        issues.Calls.Should().EndWith(["edit 5 -ready-for-agent", "edit 5 +ready-for-agent"]);
        issues.EditSignals[^1].CanBeCanceled.Should().BeFalse();
    }

    [Fact]
    public async Task AReadyLabelThatCannotBePutBack_IsSaidToBeOff()
    {
        issues.Views.Add(Issue(["ready-for-agent"]));
        issues.Edits.Enqueue(null);
        issues.Edits.Enqueue(new GitHubException("issue edit", "HTTP 502", unreachable: true));
        issues.Edits.Enqueue(new GitHubException("issue edit", "HTTP 503", unreachable: true));

        (await MarkAsync()).Should().Be(1);

        log.ToString().Should().Be(string.Join(
            Environment.NewLine,
            "mark-ready: gh issue edit failed: HTTP 502",
            "mark-ready: #5 may have lost ready-for-agent, and putting it back failed too, so add it by hand: gh issue edit failed: HTTP 503",
            ""));
    }

    [Fact]
    public async Task AnIssueNotReadyYet_KeepsItsStateWhenTheEditFails()
    {
        issues.Views.Add(Issue(["needs-triage"]));
        issues.Edits.Enqueue(new GitHubException("issue edit", "HTTP 502", unreachable: true));

        (await MarkAsync()).Should().Be(1);

        issues.Calls.Should().Equal("view 5", "labelled 5 ready-for-agent", "edit 5 +ready-for-agent -needs-triage");
    }

    [Fact]
    public async Task AnIssueTheBotMovesBack_StopsWithTheBotsLastComment()
    {
        issues.Views.AddRange([
            Issue(["needs-triage"]),
            Issue(
                ["needs-triage"],
                new IssueViewComment("github-actions", false, "an old bounce"),
                new IssueViewComment("github-actions", false, MovedBack),
                new IssueViewComment("mira", true, "a person's comment"),
                new IssueViewComment(null, false, "a deleted account's comment")),
        ]);

        (await MarkAsync()).Should().Be(1);

        log.ToString().Should().EndWith(
            $"mark-ready: the bot moved #5 back; add what it lacks and run scripts/mark-ready.sh again:{Environment.NewLine}mark-ready: {MovedBack}{Environment.NewLine}");
        output.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task AnIssueMovedBackWithoutABotComment_StopsAllTheSame()
    {
        issues.Views.AddRange([Issue(["needs-triage"]), Issue(["needs-triage"], new IssueViewComment("mira", true, "a person's comment"))]);

        (await MarkAsync()).Should().Be(1);

        log.ToString().Should().EndWith(
            $"mark-ready: the bot moved #5 back; add what it lacks and run scripts/mark-ready.sh again:{Environment.NewLine}mark-ready: {Environment.NewLine}");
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

        StartMarking(timeoutSeconds: 10);
        await PollOnceAsync();
        await PollOnceAsync();

        (await EndedAsync()).Should().Be(1);
        log.ToString().Should().EndWith($"mark-ready: #5's ready-for-agent label event never appeared; check the issue before reporting it ready{Environment.NewLine}");
        issues.Calls.Should().NotContain(call => call.StartsWith("runs", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("queued", null, Title)]
    [InlineData("completed", "skipped", Title)]
    [InlineData("completed", "cancelled", Title)]
    [InlineData("completed", "success", "Another issue")]
    public async Task ARunThatNeverChecksTheIssue_StopsAtTheTimeout(string status, string? conclusion, string title)
    {
        issues.Views.Add(Issue(["needs-triage"]));
        issues.Runs.Clear();
        issues.Runs.Add([Run(status, conclusion, title)]);

        StartMarking(timeoutSeconds: 10);
        await PollOnceAsync();
        await PollOnceAsync();

        (await EndedAsync()).Should().Be(1);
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
        (await MarkAsync(arguments)).Should().Be(2);

        log.ToString().Should().Be($"mark-ready: usage: scripts/mark-ready.sh <issue> [--release <label>]{Environment.NewLine}");
        issues.Calls.Should().BeEmpty();
    }

    [Fact]
    public void TheDefaultWaits_PollEveryFiveSecondsForTenMinutes()
        => MarkReadySettings.Default.Should().Be(new MarkReadySettings(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(10)));
}
