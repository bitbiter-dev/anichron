using Anichron.Testing.Time;
using Anichron.Tools.Processes;
using System.ComponentModel;

namespace Anichron.Tools.Tests.Unit.Processes;

public sealed class SkipsQueueLabelTests : IAsyncDisposable
{
    private readonly Timeline timeline = new();
    private string? branch = "fix/1364-one-undo-toast";
    private string issues = "";
    private string pullRequests = "";
    private Func<ProcessResult>? answer;
    private readonly ScriptedRunner runner;

    public SkipsQueueLabelTests() => runner = new ScriptedRunner(Answer);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask DisposeAsync() => timeline.DisposeAsync();

    private ProcessResult Answer(ScriptedRunner.Call call) => call switch
    {
        { FileName: "gh" } => answer?.Invoke() ?? ScriptedRunner.Ok(
            $$"""{"data":{"repository":{"issues":{"nodes":[{{issues}}]},"pullRequests":{"nodes":[{{pullRequests}}]} } } }"""),
        { Arguments: ["symbolic-ref", ..] } or { Arguments: [_, _, "symbolic-ref", ..] } => branch is null ? new ProcessResult(1, "", "") : ScriptedRunner.Ok($"{branch}\n"),
        _ => ScriptedRunner.Ok("/repo\n"),
    };

    private static string Issue(int number) => $$"""{"number":{{number}} }""";

    private static string PullRequest(int number, string label = "bug", int closes = 1, bool fork = false)
        => $$"""{"number":{{number}},"isCrossRepository":{{(fork ? "true" : "false")}},"labels":{"nodes":[{"name":"{{label}}"}]},"closingIssuesReferences":{"nodes":[{"number":{{closes}} }]} }""";

    private Task<LabelReading> ReadAsync(CancellationToken ct)
        => new SkipsQueueLabel(new GitCli(runner, "/repo", TextWriter.Null), new GhCli(runner, "/repo"), timeline.Clock).ReadAsync(ct);

    private async Task SaysAsync(bool labelled, string says) => (await ReadAsync(Ct)).Should().Be(new LabelReading(labelled, true, says));

    private const string Ordinary = "counts as ordinary work: no issue or PR of it has the label skips-queue";
    private const string Nameless = "counts as ordinary work: its branch has no open PR and names no issue";

    [Fact]
    public Task ALabelledPr_GoesFirst()
    {
        pullRequests = PullRequest(7, "skips-queue");

        return SaysAsync(true, "goes first: PR #7 has the label skips-queue");
    }

    [Fact]
    public Task ALabelledIssueThePrCloses_GoesFirst()
    {
        issues = $"{Issue(4)},{Issue(5)}";
        pullRequests = PullRequest(7, closes: 5);

        return SaysAsync(true, "goes first: issue #5 has the label skips-queue");
    }

    [Fact]
    public Task AnIssueThePrCloses_IsNamedBeforeTheOneTheBranchNames()
    {
        issues = $"{Issue(1364)},{Issue(5)}";
        pullRequests = PullRequest(7, closes: 5);

        return SaysAsync(true, "goes first: issue #5 has the label skips-queue");
    }

    [Theory]
    [InlineData("fix/1364-one-undo-toast")]
    [InlineData("1364-one-undo-toast")]
    [InlineData("fix/1360-1364-two-undo-toasts")]
    public Task ALabelledIssueTheBranchNames_GoesFirst_BeforeItHasAPr(string name)
    {
        branch = name;
        issues = Issue(1364);

        return SaysAsync(true, "goes first: issue #1364 has the label skips-queue");
    }

    [Theory]
    [InlineData("fix/1364-one-undo-toast")]
    [InlineData("fix/13640-undo")]
    public Task ANumberThatIsNoLabelledIssue_IsOrdinary(string name)
    {
        branch = name;
        issues = Issue(136);

        return SaysAsync(false, Ordinary);
    }

    [Theory]
    [InlineData("floor-xcode-27")]
    [InlineData("fix/floor/27")]
    [InlineData("27")]
    public Task ABranchThatNamesNoIssueAndHasNoPr_SaysSo(string name)
    {
        branch = name;
        issues = Issue(27);

        return SaysAsync(false, Nameless);
    }

    [Fact]
    public Task APrWithoutTheLabel_IsOrdinary()
    {
        branch = "floor-xcode-27";
        pullRequests = PullRequest(7);

        return SaysAsync(false, Ordinary);
    }

    [Fact]
    public Task AForksPrWithTheBranchsName_DoesNotCount()
    {
        branch = "floor-xcode-27";
        issues = Issue(5);
        pullRequests = PullRequest(7, "skips-queue", closes: 5, fork: true);

        return SaysAsync(false, Nameless);
    }

    [Fact]
    public async Task ADetachedHead_AsksNothing()
    {
        branch = null;

        await SaysAsync(false, Nameless);

        runner.Calls.Should().NotContain(call => call.FileName == "gh");
    }

    [Fact]
    public async Task TheQuestion_IsOneCallAboutTheBranch()
    {
        await ReadAsync(Ct);

        var arguments = runner.Calls.Should().ContainSingle(call => call.FileName == "gh").Which.Arguments;
        arguments.Take(10).Should().Equal(
            "api", "graphql", "-F", "owner={owner}", "-F", "repo={repo}", "-f", "branch=fix/1364-one-undo-toast", "-f", "label=skips-queue");
        arguments.Skip(10).Should().Equal(
            "-f",
            "query=query($owner: String!, $repo: String!, $branch: String!, $label: String!) { repository(owner: $owner, name: $repo) { "
            + "issues(states: OPEN, labels: [$label], first: 100) { nodes { number } } "
            + "pullRequests(states: OPEN, headRefName: $branch, first: 100) { nodes { number isCrossRepository "
            + "labels(first: 100) { nodes { name } } closingIssuesReferences(first: 100) { nodes { number } } } } } }");
    }

    [Fact]
    public async Task ACallThatFails_IsUnread_WithGhsReason()
    {
        answer = () => new ProcessResult(1, "", "offline\n");

        (await ReadAsync(Ct)).Should().Be(new LabelReading(
            false, false, "counts as ordinary work: its label skips-queue could not be read", ": gh api graphql failed: offline"));
    }

    [Fact]
    public async Task AMachineWithoutGh_IsUnread()
    {
        answer = () => throw new Win32Exception("no gh");

        (await ReadAsync(Ct)).Should().Be(LabelReading.Unread("no gh"));
    }

    [Fact]
    public async Task ACallThatNeverAnswers_IsEndedAfterTenSeconds()
    {
        var ended = false;
        var processes = Substitute.For<IProcessRunner>();
        processes.RunAsync("git", Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(ScriptedRunner.Ok("feature\n"));
        processes.RunAsync("gh", Arg.Any<IReadOnlyList<string>>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var never = new TaskCompletionSource<ProcessResult>();
            var ct = call.ArgAt<CancellationToken>(3);
            ct.Register(() => ended = never.TrySetCanceled(ct));
            return never.Task;
        });
        var reading = new SkipsQueueLabel(new GitCli(processes, "/repo", TextWriter.Null), new GhCli(processes, "/repo"), timeline.Clock).ReadAsync(Ct);

        timeline.Clock.Advance(TimeSpan.FromSeconds(9));
        ended.Should().BeFalse();
        timeline.Clock.Advance(TimeSpan.FromSeconds(1));

        ended.Should().BeTrue();
        (await reading.WaitAsync(Timeline.DefaultSilenceLimit, Ct)).Should().Be(LabelReading.Unread("no answer within 10 seconds"));
    }

    [Fact]
    public async Task ASignal_IsNoAnswer()
        => await FluentActions.Awaiting(() => ReadAsync(new CancellationToken(canceled: true))).Should().ThrowAsync<OperationCanceledException>();
}
