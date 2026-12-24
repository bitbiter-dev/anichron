using Anichron.Testing.Time;
using Anichron.Tools.Processes;
using Anichron.Tools.Releasing;
using Anichron.Tools.Terminal;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Releasing;

public sealed class ReleaseWizardToolTests : IAsyncDisposable
{
    private readonly Timeline timeline = new();
    private readonly StringWriter log = new();
    private readonly StringWriter output = new();
    private readonly IConsole console = Substitute.For<IConsole>();
    private readonly ScriptedRunner runner = new(call => call switch
    {
        _ when call.Line.Contains("/rulesets?", StringComparison.Ordinal) => ScriptedRunner.Ok(/*lang=json,strict*/ """[{"id":3}]"""),
        _ when call.Line.Contains("/rulesets/3", StringComparison.Ordinal) => ScriptedRunner.Ok(ReleaseGitHubPortTests.Ruleset),
        { FileName: "gh" } => ScriptedRunner.Ok("[]"),
        _ when call.Arguments.Contains("ls-remote") => new ProcessResult(1, "", "no tags today"),
        _ => ScriptedRunner.Ok("/repo\n"),
    });

    public async ValueTask DisposeAsync()
    {
        await timeline.DisposeAsync();
        await log.DisposeAsync();
        await output.DisposeAsync();
    }

    private Task<int> RunAsync(params string[] arguments)
        => Dispatched.RunAsync(
            "release-wizard",
            (seams, ct) => ReleaseWizardTool.RunAsync(
                arguments, new ToolSeams(runner, "/repo", timeline.Clock, _ => null, output, log) { Say = seams.Say }, console, "/home/mira", ct),
            log,
            CancellationToken.None);

    [Fact]
    public async Task AnArgument_IsAUsageError()
    {
        (await RunAsync("v1.0.0")).Should().Be(2);

        log.ToString().Should().Be($"release-wizard: usage: scripts/release-wizard.sh{Environment.NewLine}");
    }

    [Fact]
    public async Task WithoutATerminal_ItRefuses_BeforeAnyCall()
    {
        console.IsInputRedirected.Returns(true);

        (await RunAsync()).Should().Be(1);

        log.ToString().Should().Be($"release-wizard: only a person at a terminal can release{Environment.NewLine}");
        runner.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task OnATerminal_ItRunsAgainstTheCheckoutAndItsRepository()
    {
        (await RunAsync()).Should().Be(1);

        runner.Calls.Should().OnlyContain(call => call.WorkingDirectory == "/repo");
        log.ToString().Should().Contain("no tags today");
    }
}
