using Anichron.Testing.Time;
using Anichron.Tools.HandsOn;
using Anichron.Tools.Processes;
using Anichron.Tools.Terminal;
using Anichron.Tools.Tests.Unit.Processes;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

public sealed class HandsOnToolTests : IAsyncDisposable
{
    private readonly Timeline timeline = new();
    private readonly StringWriter log = new();
    private readonly StringWriter output = new();
    private readonly IConsole console = Substitute.For<IConsole>();
    private IProcessRunner runner = new ScriptedRunner(call => throw new InvalidOperationException($"unexpected call: {call.Line}"));

    public async ValueTask DisposeAsync()
    {
        await timeline.DisposeAsync();
        await log.DisposeAsync();
        await output.DisposeAsync();
    }

    private Task<int> RunAsync(params string[] arguments) => RunInAsync("/repo", _ => null, false, arguments);

    private Task<int> RunInAsync(string root, Func<string, string?> environment, bool signalled, params string[] arguments)
        => Dispatched.RunAsync(
            "hands-on",
            (seams, ct) => HandsOnTool.RunAsync(
                arguments, new ToolSeams(runner, root, timeline.Clock, environment, output, log) { Say = seams.Say }, console, new FakeHandsOnGit(), ct),
            log,
            new CancellationToken(signalled));

    private static ConsoleKeyInfo Pressed(char key) => new(key, default, false, false, false);

    [Theory]
    [InlineData("check", "now")]
    [InlineData("now")]
    [InlineData("ask")]
    [InlineData("record", "report.json", "home.a", "2026-01-01T00:01:00Z")]
    [InlineData("record", "report.json", "home.a", "2026-01-01T00:01:00Z", "12", "13")]
    public async Task HandsOnWithAWrongArgument_IsAUsageError(params string[] arguments)
    {
        (await RunAsync(arguments)).Should().Be(2);

        log.ToString().Should().Be($"hands-on: usage: scripts/hands-on.sh [check | floor | ask <check id>... | record <report> <id> <answeredAt> (<issue> | dropped <reason>)]{Environment.NewLine}");
    }

    private ScriptedRunner Testbed(string arities)
    {
        var scripted = new ScriptedRunner(call => call switch
        {
            { Arguments: ["arities"] } => ScriptedRunner.Ok(arities),
            { Arguments: ["cases"] } => ScriptedRunner.Ok("[]"),
            { Arguments: ["status"] } => ScriptedRunner.Ok(/*lang=json,strict*/ """{"build":{"api":{"image":"api:edge"},"worker":{"image":"worker:edge"}},"knobs":{}}"""),
            { Arguments: ["pull"] } => new ProcessResult(1, "", ""),
            _ => ScriptedRunner.Ok(""),
        });
        runner = scripted;
        return scripted;
    }

    private static Dictionary<string, string> HandsOnEnvironment(string checks, string reports) => new()
    {
        ["HANDS_ON_CHECKS"] = checks,
        ["HANDS_ON_REPORTS"] = reports,
        ["HANDS_ON_TESTBED"] = "/fake/testbed.sh",
    };

    [Fact]
    public async Task HandsOnCheck_ValidatesTheFileTheEnvironmentNames_AgainstTheTestbedsListing()
    {
        var folder = new ScratchDirectory(Path.GetTempPath(), "hands-on-command-");
        try
        {
            var checks = HandsOnFixture.Files().WriteTo(folder.Path);
            var scripted = Testbed(/*lang=json,strict*/ """{"fast":0,"normal":0,"unlock":0}""");
            var environment = HandsOnEnvironment(checks, folder.Path);

            (await RunInAsync("/repo", environment.GetValueOrDefault, false, "check")).Should().Be(1);

            log.ToString().Should().Be("hands-on: area session, step 1: [\"expire-session\",\"mira\"] is not a command a step may run (fast, normal, unlock)\n");
            scripted.Calls.Should().BeEquivalentTo(
                [new ScriptedRunner.Call("/fake/testbed.sh", ["arities"], "/repo", ""), new ScriptedRunner.Call("/fake/testbed.sh", ["cases"], "/repo", "")]);
        }
        finally
        {
            folder.Dispose();
        }
    }

    [Fact]
    public async Task HandsOnCheck_PassesAValidFile_AndSaysNothing()
    {
        var folder = new ScratchDirectory(Path.GetTempPath(), "hands-on-command-");
        try
        {
            var checks = HandsOnFixture.Files().WriteTo(folder.Path);
            Testbed(FakeTestbed.Commands.ToJsonString());

            (await RunInAsync("/repo", HandsOnEnvironment(checks, folder.Path).GetValueOrDefault, false, "check")).Should().Be(0);

            $"{log}{output}".Should().BeEmpty();
        }
        finally
        {
            folder.Dispose();
        }
    }

    [Fact]
    public async Task HandsOnFloor_PrintsWhatTheFloorSimulatorsReportsSay()
    {
        var folder = new ScratchDirectory(Path.GetTempPath(), "hands-on-command-");
        try
        {
            var files = HandsOnFixture.Files();
            files.Index["devices"]!["ios-floor-simulator"] = "Floor";
            files.CheckOf("session", 0)["devices"] = new JsonArray("ios-floor-simulator");
            files.CheckOf("session", 2)["devices"] = new JsonArray("ios-floor-simulator");
            var checks = files.WriteTo(folder.Path);
            Testbed(FakeTestbed.Commands.ToJsonString());
            var report = Path.Combine(folder.Path, "ios-floor-simulator", "1.json");
            Directory.CreateDirectory(Path.GetDirectoryName(report)!);
            await File.WriteAllTextAsync(
                report,
                /*lang=json,strict*/ """{"finished":"2026-01-01T00:00:00Z","build":{"api":{"revision":"abc"},"worker":{"revision":"abc"}},"results":[{"id":"session.a","answer":"ok"}]}""",
                TestContext.Current.CancellationToken);

            (await RunInAsync("/repo", HandsOnEnvironment(checks, folder.Path).GetValueOrDefault, false, "floor")).Should().Be(0);

            output.ToString().Should().Be($$"""[{"commit":"abc","issues":[],"unanswered":["session.c"]}]{{Environment.NewLine}}""");
        }
        finally
        {
            folder.Dispose();
        }
    }

    [Fact]
    public async Task HandsOnCheck_ReadsTheRepositorysFilesByDefault()
    {
        var scripted = Testbed("{}");

        await RunAsync("check");

        log.ToString().Should().Be("hands-on: /repo/tools/hands-on/checks.json is not valid JSON\n");
        scripted.Calls.Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HandsOn_ReadsKeysFromAPipeOrTheTerminal(bool redirected)
    {
        var folder = new ScratchDirectory(Path.GetTempPath(), "hands-on-command-");
        try
        {
            var checks = HandsOnFixture.Files().WriteTo(folder.Path);
            Testbed(FakeTestbed.Commands.ToJsonString());
            console.IsInputRedirected.Returns(redirected);
            console.In.Returns(new StringReader("1\ns"));
            console.KeyAvailable.Returns(true);
            console.Width.Returns(80);
            console.ReadKey().Returns(Pressed('1'), Pressed('\r'), Pressed('s'), Pressed('\u0004'));
            var environment = HandsOnEnvironment(checks, folder.Path);
            environment["HANDS_ON_TICK"] = "0.5";

            (await RunInAsync("/repo", environment.GetValueOrDefault, false)).Should().Be(0);

            output.ToString().Should().Contain("  1 Phone\n  2 Laptop\nDevice? ").And.Contain("Pulling the latest build:").And.Contain("Scope? ").And.EndWith("\nStopped.\n");
            console.ReceivedCalls().Count(call => call.GetMethodInfo().Name == nameof(IConsole.ReadKey)).Should().Be(redirected ? 0 : 4);
        }
        finally
        {
            folder.Dispose();
        }
    }

    [Fact]
    public async Task HandsOn_EndsWithTheSignalsCode()
    {
        var folder = new ScratchDirectory(Path.GetTempPath(), "hands-on-command-");
        try
        {
            var checks = HandsOnFixture.Files().WriteTo(folder.Path);
            Testbed(FakeTestbed.Commands.ToJsonString());
            console.IsInputRedirected.Returns(true);
            console.In.Returns(new StringReader(""));

            (await RunInAsync("/repo", HandsOnEnvironment(checks, folder.Path).GetValueOrDefault, true))
                .Should().Be(Dispatched.SignalCode);
        }
        finally
        {
            folder.Dispose();
        }
    }

    [Fact]
    public async Task HandsOn_ResumesFromTheReportsTheEnvironmentNames()
    {
        var folder = new ScratchDirectory(Path.GetTempPath(), "hands-on-command-");
        try
        {
            var checks = HandsOnFixture.Files().WriteTo(folder.Path);
            var unfinished = Path.Combine(folder.Path, "phone", "20260101T000000Z.json");
            Directory.CreateDirectory(Path.GetDirectoryName(unfinished)!);
            await File.WriteAllTextAsync(unfinished, HandsOnFixture.Unfinished(), TestContext.Current.CancellationToken);
            Testbed(FakeTestbed.Commands.ToJsonString());
            console.IsInputRedirected.Returns(true);
            console.In.Returns(new StringReader(StartKeys.Resume() + "q"));

            (await RunInAsync("/repo", HandsOnEnvironment(checks, folder.Path).GetValueOrDefault, false)).Should().Be(0);

            output.ToString().Should().Contain($"Resuming {unfinished} (all).");
        }
        finally
        {
            folder.Dispose();
        }
    }

    [Fact]
    public async Task HandsOn_TakesItsTickFromTheEnvironment()
    {
        var folder = new ScratchDirectory(Path.GetTempPath(), "hands-on-command-");
        try
        {
            var checks = HandsOnFixture.Files().WriteTo(folder.Path);
            Testbed(FakeTestbed.Commands.ToJsonString());
            console.IsInputRedirected.Returns(true);
            console.In.Returns(new StringReader(""));
            var environment = HandsOnEnvironment(checks, folder.Path);
            environment["HANDS_ON_TICK"] = "0";

            (await RunInAsync("/repo", environment.GetValueOrDefault, false)).Should().Be(1);

            log.ToString().Should().Contain("HANDS_ON_TICK is not a number of seconds above 0: 0");
        }
        finally
        {
            folder.Dispose();
        }
    }

    [Fact]
    public async Task HandsOn_FindsTheChecksReportsAndTestbedInTheCheckoutByDefault()
    {
        var root = new ScratchDirectory(Path.GetTempPath(), "hands-on-root-");
        try
        {
            HandsOnFixture.Files().WriteTo(Path.Combine(root.Path, "tools", "hands-on"));
            var unfinished = Path.Combine(root.Path, "testbed", "reports", "phone", "20260101T000000Z.json");
            Directory.CreateDirectory(Path.GetDirectoryName(unfinished)!);
            await File.WriteAllTextAsync(unfinished, HandsOnFixture.Unfinished(), TestContext.Current.CancellationToken);
            var scripted = Testbed(FakeTestbed.Commands.ToJsonString());
            console.IsInputRedirected.Returns(true);
            console.In.Returns(new StringReader(StartKeys.Resume() + "q"));

            (await RunInAsync(root.Path, _ => null, false)).Should().Be(0);

            output.ToString().Should().Contain($"Resuming {unfinished} (all).");
            scripted.Calls.Select(call => call.FileName).Distinct().Should().Equal(Path.Combine(root.Path, "scripts", "testbed.sh"));
        }
        finally
        {
            root.Dispose();
        }
    }

    [Fact]
    public async Task HandsOnAsk_StartsARunOfTheNamedChecks()
    {
        var folder = new ScratchDirectory(Path.GetTempPath(), "hands-on-command-");
        try
        {
            var checks = HandsOnFixture.Files().WriteTo(folder.Path);
            Testbed(FakeTestbed.Commands.ToJsonString());
            console.IsInputRedirected.Returns(true);
            console.In.Returns(new StringReader(""));

            (await RunInAsync("/repo", HandsOnEnvironment(checks, folder.Path).GetValueOrDefault, false, "ask", "session.c", "home.a")).Should().Be(0);

            output.ToString().Should().StartWith("  1 Laptop\nDevice? ");
        }
        finally
        {
            folder.Dispose();
        }
    }
}
