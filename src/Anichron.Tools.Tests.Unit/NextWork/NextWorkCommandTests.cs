using Anichron.Tools.NextWork;
using Anichron.Tools.Processes;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.NextWork;

public sealed class NextWorkCommandTests : IAsyncDisposable
{
    private readonly StringWriter log = new();
    private readonly StringWriter output = new();
    private IProcessRunner runner = new ScriptedRunner(call => throw new InvalidOperationException($"unexpected call: {call.Line}"));

    public async ValueTask DisposeAsync()
    {
        await log.DisposeAsync();
        await output.DisposeAsync();
    }

    private Task<int> RunAsync(params string[] arguments)
        => Dispatched.RunAsync("next-work", ct => NextWorkCommand.RunAsync(arguments, runner, "/repo", output, ct), log, CancellationToken.None);

    [Theory]
    [InlineData("unknown option: --raw", "--raw")]
    [InlineData("unknown option: ready", "ready")]
    [InlineData("unknown table: nope (one of ready, design, grilling, human, no-release, ideas, noted)", "--table", "nope")]
    [InlineData("--release needs a value", "--table", "ready", "--release")]
    [InlineData("--milestone needs a value", "--milestone")]
    [InlineData("--table needs a value", "--table")]
    public async Task NextWorkWithAWrongArgument_IsAUsageErrorBeforeAnyCall(string error, params string[] arguments)
    {
        (await RunAsync(arguments)).Should().Be(2);

        log.ToString().Should().Be(
            $"next-work: {error}{Environment.NewLine}"
            + $"next-work: usage: scripts/next-work.sh [--release <label>]... [--milestone <title>]... [--table <name>]...{Environment.NewLine}");
        ((ScriptedRunner)runner).Calls.Should().BeEmpty();
    }

    [Theory]
    [InlineData("ready")]
    [InlineData("design")]
    [InlineData("grilling")]
    [InlineData("human")]
    [InlineData("no-release")]
    [InlineData("ideas")]
    [InlineData("noted")]
    public async Task NextWork_TakesEachTable(string table)
    {
        (await RunAsync("--table", table, "--release")).Should().Be(2);

        log.ToString().Should().StartWith($"next-work: --release needs a value{Environment.NewLine}");
    }

    [Fact]
    public async Task NextWork_PrintsTheReport_Filtered()
    {
        runner = new ScriptedRunner(call => call switch
        {
            { FileName: "/repo/scripts/state-labels.sh" } => ScriptedRunner.Ok("ready-for-agent\n"),
            { FileName: "/repo/scripts/issue-readiness.sh" } => ScriptedRunner.Ok(""),
            { FileName: "git" } => ScriptedRunner.Ok(""),
            { FileName: "gh", Arguments: ["api", "graphql", ..] } => ScriptedRunner.Ok(
                /*lang=json,strict*/ """
                {"data":{"repository":{"issues":{"pageInfo":{"hasNextPage":false,"endCursor":null},"nodes":[
                  {"number":7,"title":"Seven","body":"","author":null,"milestone":{"title":"Epic"},"issueDependenciesSummary":{"blockedBy":0,"blocking":0},"parent":null,
                   "labels":{"pageInfo":{"hasNextPage":false},"nodes":[{"name":"ready-for-agent"},{"name":"alpha"}]},
                   "assignees":{"pageInfo":{"hasNextPage":false},"nodes":[]},
                   "subIssues":{"pageInfo":{"hasNextPage":false},"nodes":[]},
                   "comments":{"pageInfo":{"hasNextPage":false},"nodes":[]}},
                  {"number":8,"title":"Eight","body":"","author":null,"milestone":{"title":"Other"},"issueDependenciesSummary":{"blockedBy":0,"blocking":0},"parent":null,
                   "labels":{"pageInfo":{"hasNextPage":false},"nodes":[{"name":"ready-for-agent"},{"name":"beta"}]},
                   "assignees":{"pageInfo":{"hasNextPage":false},"nodes":[]},
                   "subIssues":{"pageInfo":{"hasNextPage":false},"nodes":[]},
                   "comments":{"pageInfo":{"hasNextPage":false},"nodes":[]}}]}}}}
                """),
            { FileName: "gh", Arguments: ["api", ..] } => ScriptedRunner.Ok("[]"),
            _ => ScriptedRunner.Ok("[]"),
        });

        (await RunAsync("--release", "alpha", "--release", "beta", "--milestone", "Epic", "--table", "ready")).Should().Be(0);

        output.ToString().Should().Be("""
            ## Ready to implement

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #7 | Seven | alpha | ready; Epic, not in its order |

            1 issue.

            **Also noted:** none.

            """);
        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task NextWork_WithAFailingCall_SaysSoAndExitsOne()
    {
        runner = new ScriptedRunner(_ => new ProcessResult(1, "", "no labels\n"));

        (await RunAsync()).Should().Be(1);

        log.ToString().Should().Be($"next-work: /repo/scripts/state-labels.sh failed: no labels{Environment.NewLine}");
        output.ToString().Should().BeEmpty();
    }
}
