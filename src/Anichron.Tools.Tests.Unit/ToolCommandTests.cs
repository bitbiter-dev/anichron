using Anichron.Testing.Time;
using Anichron.Tools.Processes;
using Anichron.Tools.Terminal;
using Anichron.Tools.Tests.Unit.Processes;
using Anichron.Tools.Tests.Unit.Stryker;

namespace Anichron.Tools.Tests.Unit;

public sealed class ToolCommandTests : IAsyncDisposable
{
    private const int Signal = 143;

    private readonly StringWriter log = new();
    private readonly StringWriter output = new();
    private readonly ScriptedRunner runner = new(_ => new ProcessResult(128, "", "fatal: not a git repository\n"));

    public async ValueTask DisposeAsync()
    {
        await log.DisposeAsync();
        await output.DisposeAsync();
    }

    private readonly Timeline timeline = new();

    private ToolSeams Seams => new(runner, "/repo", timeline.Clock, _ => null, output, log) { CallerGone = () => false };

    private Task<int> RunAsync(params string[] arguments) => ToolCommand.RunAsync(arguments, Seams, () => Signal, CancellationToken.None);

    private Task<int> RunAsync(Tool tool, CancellationToken ct, params string[] arguments)
        => ToolCommand.RunAsync([("first", (_, _, _) => Task.FromResult(-1)), ("tool", tool)], ["tool", .. arguments], Seams, () => Signal, ct);

    [Theory]
    [InlineData]
    [InlineData("merge")]
    [InlineData("--preflight")]
    public async Task AnUnknownTool_IsAUsageError_ThatNamesEveryTool(params string[] arguments)
    {
        (await RunAsync(arguments)).Should().Be(2);

        log.ToString().Should().Be(
            $"usage: Anichron.Tools land | mutation-changed | mutation-report | mutation-runs | ui-mutation | dod | next-work | hands-on | release-wizard | mark-ready | arch-review | verify | slots | heavy-turn | light-turn [<argument>...]{Environment.NewLine}");
        runner.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task ATool_RunsOnTheArgumentsAfterItsName_AgainstTheSeams()
    {
        IReadOnlyList<string>? given = null;
        ToolSeams? seams = null;

        var code = await RunAsync(
            (arguments, toolSeams, _) =>
            {
                (given, seams) = (arguments, toolSeams);
                return Task.FromResult(5);
            },
            CancellationToken.None,
            "a",
            "b");

        code.Should().Be(5);
        given.Should().Equal("a", "b");
        seams.Should().Be(Seams with { Say = seams.Say });
        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task WhyAToolStopped_IsRed_OnATerminal()
    {
        (await ToolCommand.RunAsync(
            [("tool", (_, _, _) => throw new ToolStopException("no"))], ["tool"], Seams with { Ink = new Ink(true) }, () => Signal, CancellationToken.None))
            .Should().Be(1);

        log.ToString().Should().Be($"tool: \u001b[31mno\u001b[0m{Environment.NewLine}");
    }

    [Fact]
    public async Task WhatAToolSays_IsSaidWithItsName_OnEveryLine()
    {
        var code = await RunAsync(
            async (_, seams, _) =>
            {
                await seams.Say.WriteLineAsync("first\nsecond".AsMemory(), TestContext.Current.CancellationToken);
                await seams.Log.WriteLineAsync("shown".AsMemory(), TestContext.Current.CancellationToken);
                return 0;
            },
            CancellationToken.None);

        code.Should().Be(0);
        log.ToString().Should().Be($"tool: first\ntool: second{Environment.NewLine}shown{Environment.NewLine}");
    }

    [Fact]
    public async Task AStop_IsSaidWithTheToolsName_OnEveryLine_AndEndsWithItsCode()
    {
        (await RunAsync((_, _, _) => throw new ToolStopException("first\nsecond", 3), CancellationToken.None)).Should().Be(3);

        log.ToString().Should().Be($"tool: first{Environment.NewLine}tool: second{Environment.NewLine}");
    }

    [Fact]
    public async Task AStopAfterASignal_EndsWithTheSignalsCode()
    {
        (await RunAsync((_, _, _) => throw new ToolStopException("put back", 3), new CancellationToken(canceled: true))).Should().Be(Signal);

        log.ToString().Should().Be($"tool: put back{Environment.NewLine}");
    }

    [Fact]
    public async Task AStopThatOutlastsTheSignal_EndsWithItsOwnCode()
    {
        (await RunAsync((_, _, _) => throw new ToolStopException("merged", 3, outlastsSignal: true), new CancellationToken(canceled: true))).Should().Be(3);

        log.ToString().Should().Be($"tool: merged{Environment.NewLine}");
    }

    [Fact]
    public async Task ACancelledRun_EndsWithTheSignalsCode_AndNoStackTrace()
    {
        (await RunAsync((_, _, ct) => Task.FromCanceled<int>(ct), new CancellationToken(canceled: true))).Should().Be(Signal);

        log.ToString().Should().Be($"tool: stopped by a signal{Environment.NewLine}");
    }

    [Fact]
    public async Task ACancellationWithoutASignal_IsNoStop()
    {
        using var other = new CancellationTokenSource();
        await other.CancelAsync();

        await FluentActions.Awaiting(() => RunAsync((_, _, _) => Task.FromCanceled<int>(other.Token), CancellationToken.None))
            .Should().ThrowAsync<OperationCanceledException>();
    }

    [Theory]
    [InlineData(2, "land: usage: scripts/land.sh (from the worktree of the branch to land)", "land", "now")]
    [InlineData(2, "mutation-changed: unknown option: --nope", "mutation-changed", "--nope")]
    [InlineData(2, "mutation-report: usage: mutation-report tally <report>", "mutation-report")]
    [InlineData(1, "ui-mutation: git rev-parse failed: fatal: not a git repository", "ui-mutation", "setup")]
    [InlineData(2, "mutation-runs: usage: scripts/mutation-runs.sh", "mutation-runs", "now")]
    [InlineData(2, "dod: usage: scripts/dod.sh context <pr> | apply <pr> | check", "dod")]
    [InlineData(2, "next-work: unknown option: --nope", "next-work", "--nope")]
    [InlineData(2, "hands-on: usage: scripts/hands-on.sh [check | floor | status [<commit>] |", "hands-on", "now")]
    [InlineData(2, "release-wizard: usage: scripts/release-wizard.sh", "release-wizard", "now")]
    [InlineData(2, "mark-ready: usage: scripts/mark-ready.sh <issue> [--release <label>]", "mark-ready")]
    [InlineData(2, "arch-review: usage: scripts/arch-review.sh range | file", "arch-review")]
    public async Task EachTool_RunsByItsName(int code, string said, params string[] arguments)
    {
        (await RunAsync(arguments)).Should().Be(code);

        log.ToString().Should().StartWith(said);
        output.ToString().Should().BeEmpty();
    }

    [Theory]
    [InlineData("land")]
    [InlineData("mutation-changed")]
    [InlineData("mutation-report", "merge-parts")]
    [InlineData("mutation-runs")]
    [InlineData("ui-mutation", "setup")]
    [InlineData("dod", "check")]
    [InlineData("next-work")]
    [InlineData("hands-on", "check")]
    [InlineData("mark-ready", "5")]
    [InlineData("arch-review", "range")]
    public async Task EachTool_EndsACancelledRunWithTheSignalsCode_AndNoStackTrace(params string[] arguments)
    {
        var parts = new ScratchDirectory(Path.GetTempPath(), "tool-command-");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(parts.Path, "mutation-report.json"), StrykerReports.Of("Killed").ToJsonString(), TestContext.Current.CancellationToken);
            var run = arguments is [_, "merge-parts"]
                ? [.. arguments, /*lang=json,strict*/ """[{"name":"App","project":"App.csproj"}]""", parts.Path, Path.Combine(parts.Path, "out")]
                : arguments;

            (await ToolCommand.RunAsync(run, Seams, () => Signal, new CancellationToken(canceled: true))).Should().Be(Signal);

            log.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Should().AllSatisfy(line => line.Should().StartWith($"{arguments[0]}: "))
                .And.Contain($"{arguments[0]}: stopped by a signal");
        }
        finally
        {
            parts.Dispose();
        }
    }
}
