using Anichron.Tools.NextWork;

namespace Anichron.Tools.Tests.Unit.NextWork;

public sealed class NextWorkCommandTests : IAsyncDisposable
{
    private readonly StringWriter log = new();
    private readonly StringWriter output = new();
    private readonly IIssueTracker gitHub = Substitute.For<IIssueTracker>();
    private readonly IWorktrees git = Substitute.For<IWorktrees>();
    private readonly ILabelScripts scripts = Substitute.For<ILabelScripts>();

    public async ValueTask DisposeAsync()
    {
        await log.DisposeAsync();
        await output.DisposeAsync();
    }

    private Task<int> RunAsync(params string[] arguments)
        => Dispatched.RunAsync("next-work", ct => NextWorkCommand.RunAsync(arguments, new GitHubSnapshot(gitHub, git, scripts), output, ct), log, CancellationToken.None);

    [Theory]
    [InlineData("unknown option: --raw", "--raw")]
    [InlineData("unknown option: ready", "ready")]
    [InlineData("unknown table: nope (one of ready, design, grilling, human, in-progress, blocked, needs-info, relabel, parents, ideas, no-release)", "--table", "nope")]
    [InlineData("--release needs a value", "--table", "ready", "--release")]
    [InlineData("--milestone needs a value", "--milestone")]
    [InlineData("--table needs a value", "--table")]
    public async Task NextWorkWithAWrongArgument_IsAUsageErrorBeforeAnyCall(string error, params string[] arguments)
    {
        (await RunAsync(arguments)).Should().Be(2);

        log.ToString().Should().Be(
            $"next-work: {error}{Environment.NewLine}"
            + $"next-work: usage: scripts/next-work.sh [--release <label>]... [--milestone <title>]... [--table <name>]...{Environment.NewLine}");
        gitHub.ReceivedCalls().Should().BeEmpty();
        scripts.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData("ready")]
    [InlineData("design")]
    [InlineData("grilling")]
    [InlineData("human")]
    [InlineData("in-progress")]
    [InlineData("blocked")]
    [InlineData("needs-info")]
    [InlineData("relabel")]
    [InlineData("parents")]
    [InlineData("ideas")]
    [InlineData("no-release")]
    public async Task NextWork_TakesEachTable(string table)
    {
        (await RunAsync("--table", table, "--release")).Should().Be(2);

        log.ToString().Should().StartWith($"next-work: --release needs a value{Environment.NewLine}");
    }

    [Fact]
    public async Task NextWork_PrintsTheReport_Filtered()
    {
        scripts.StateLabelsAsync(Arg.Any<CancellationToken>()).Returns(["ready-for-agent"]);
        scripts.MissingPartsAsync(Arg.Any<IssueText>(), Arg.Any<CancellationToken>()).Returns([]);
        gitHub.OpenIssuesAsync(Arg.Any<CancellationToken>()).Returns(
        [
            new OpenIssue(7, "https://github.com/o/r/issues/7", "Seven", "", null, ["ready-for-agent", "alpha"], "Epic", [], [], null, [], []),
            new OpenIssue(8, "https://github.com/o/r/issues/8", "Eight", "", null, ["ready-for-agent", "beta"], "Other", [], [], null, [], []),
        ]);

        (await RunAsync("--release", "alpha", "--release", "beta", "--milestone", "Epic", "--table", "ready")).Should().Be(0);

        output.ToString().Should().Be("""
            ## Ready to implement

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #7 | Seven | alpha | ready; Epic, not in its order |

            1 issue.

            """);
        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task NextWork_WithAFailingCall_SaysSoAndExitsOne()
    {
        scripts.StateLabelsAsync(Arg.Any<CancellationToken>()).Returns<IReadOnlyList<string>>(_ => throw new ToolStopException("/repo/scripts/state-labels.sh failed: no labels"));

        (await RunAsync()).Should().Be(1);

        log.ToString().Should().Be($"next-work: /repo/scripts/state-labels.sh failed: no labels{Environment.NewLine}");
        output.ToString().Should().BeEmpty();
    }
}
