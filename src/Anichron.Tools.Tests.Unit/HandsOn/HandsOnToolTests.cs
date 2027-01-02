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
    private readonly FakeHandsOnGitHub gitHub = new();
    private readonly FakeHandsOnGit git = new();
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
                arguments, new ToolSeams(runner, root, timeline.Clock, environment, output, log) { Say = seams.Say }, console, git, gitHub, ct),
            log,
            new CancellationToken(signalled));

    private static ConsoleKeyInfo Pressed(char key) => new(key, default, false, false, false);

    [Theory]
    [InlineData("check", "now")]
    [InlineData("now")]
    [InlineData("ask")]
    [InlineData("verify", "report.json", "other.json")]
    [InlineData("status", "abc", "def")]
    [InlineData("record", "report.json", "home.a", "2026-01-01T00:01:00Z")]
    [InlineData("record", "report.json", "home.a", "2026-01-01T00:01:00Z", "12", "13")]
    public async Task HandsOnWithAWrongArgument_IsAUsageError(params string[] arguments)
    {
        (await RunAsync(arguments)).Should().Be(2);

        log.ToString().Should().Be($"hands-on: usage: scripts/hands-on.sh [check | floor | status [<commit>] | ask <check id>... | verify [<report>] [--all] | record <report> <id> <answeredAt> (<issue> | dropped <reason>)]{Environment.NewLine}");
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

            output.ToString().Should().Be($$"""[{"commit":"abc","findings":[],"unanswered":["session.c"]}]{{Environment.NewLine}}""");
        }
        finally
        {
            folder.Dispose();
        }
    }

    [Theory]
    [InlineData(false, 3)]
    [InlineData(true, 0)]
    public async Task HandsOnStatus_JudgesTheFetchedMaster_AndExitsWith3WhileACheckIsOpen(bool passed, int code)
    {
        using var folder = new ScratchDirectory(Path.GetTempPath(), "hands-on-command-");
        var files = HandsOnFixture.Files();
        files.CheckOf("session", 0)["blocking"] = !passed;
        files.CheckOf("session", 2)["blocking"] = false;
        files.CheckOf("home", 1)["blocking"] = false;
        git.Checks["origin/master"] = files.AtCommit("c1");

        (await RunInAsync("/repo", HandsOnEnvironment("/none", folder.Path).GetValueOrDefault, false, "status")).Should().Be(code);

        output.ToString().Should().StartWith("**Blocking hands-on checks at c1**\n\n### Phone\n\n0 of ").And.EndWith(passed ? "0 of 0 passed.\n" : "(1): `session.a`\n");
        git.Calls.Should().Equal("fetch", "checks origin/master");
        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task HandsOnStatus_OfANamedCommit_FetchesNothing()
    {
        using var folder = new ScratchDirectory(Path.GetTempPath(), "hands-on-command-");
        git.Checks["c1"] = HandsOnFixture.Files().AtCommit("c1");

        (await RunInAsync("/repo", HandsOnEnvironment("/none", folder.Path).GetValueOrDefault, false, "status", "c1")).Should().Be(3);

        git.Calls.Should().Equal("checks c1");
    }

    [Fact]
    public async Task HandsOnStatus_StopsWhenMasterCannotBeFetched()
    {
        git.FetchFails = true;

        (await RunAsync("status")).Should().Be(1);

        log.ToString().Should().Be($"hands-on: cannot fetch master{Environment.NewLine}");
        output.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task HandsOnCheck_ReadsTheRepositorysFilesByDefault()
    {
        var scripted = Testbed("{}");

        await RunAsync("check");

        log.ToString().Should().StartWith("hands-on: /repo/tools/hands-on/checks.json cannot be read: ");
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

            output.ToString().Should().Contain("  1 Phone\n  2 Laptop\nDevice? ").And.Contain("Pulling the latest build:").And.Contain("Scope? ").And.EndWith(redirected ? "\nStopped.\n" : "\nStopped.\n\u001b[?2004l");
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

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task HandsOnVerify_AsksAReportsFindings_OrTheLatestRuns(bool named, bool all)
    {
        using var folder = new ScratchDirectory(Path.GetTempPath(), "hands-on-command-");
        var checks = HandsOnFixture.Files().WriteTo(folder.Path);
        var report = Path.Combine(folder.Path, "phone", "20260101T000000Z.json");
        Directory.CreateDirectory(Path.GetDirectoryName(report)!);
        const string finding = /*lang=json,strict*/ """{"id":"home.a","answer":"finding","finding":"late","issue":4,"answeredAt":"2026-01-01T00:01:00Z"}""";
        await File.WriteAllTextAsync(report, HandsOnFixture.Unfinished(results: finding), TestContext.Current.CancellationToken);
        gitHub.Issues[4] = new FindingIssue(4, "Home", FindingIssueState.Open, []);
        Testbed(FakeTestbed.Commands.ToJsonString());
        console.IsInputRedirected.Returns(true);
        console.In.Returns(new StringReader($"{(named ? "" : StartKeys.Phone + "\n")}{StartKeys.NoBaseline}q"));

        (await RunInAsync(
            "/repo", HandsOnEnvironment(checks, folder.Path).GetValueOrDefault, false, ["verify", .. named ? [report] : Array.Empty<string>(), .. all ? ["--all"] : Array.Empty<string>()]))
            .Should().Be(0);

        output.ToString().Should().Contain($"Asked again: {(all ? 1 : 0)} of 1 findings of {report}\n");
        output.ToString().Contains("Device? ", StringComparison.Ordinal).Should().Be(!named);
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

    [Theory]
    [InlineData(false, false, "xterm", true, true)]
    [InlineData(true, false, "xterm", false, true)]
    [InlineData(false, true, "xterm", false, true)]
    [InlineData(false, false, "dumb", false, false)]
    [InlineData(false, false, "", false, false)]
    [InlineData(false, false, null, false, false)]
    public void Views_ArePaintedInPlaceAndColoured_OnlyAtATerminalThatCan(bool inputRedirected, bool outputRedirected, string? terminal, bool painted, bool coloured)
    {
        console.IsInputRedirected.Returns(inputRedirected);
        console.IsOutputRedirected.Returns(outputRedirected);
        console.Width.Returns(70);

        var display = new HandsOnSeams(console, output, log, new FakeTestbed(), new FakeHandsOnGit(), gitHub, timeline.Clock, new Ink(true), terminal).Display;

        display.Ink.Should().Be(new Ink(coloured));
        (display.Width?.Invoke()).Should().Be(painted ? 70 : null);
    }

    [Fact]
    public async Task HandsOn_ReadsTheTerminalFromItsEnvironment_AndColoursWithItsInk()
    {
        var folder = new ScratchDirectory(Path.GetTempPath(), "hands-on-command-");
        try
        {
            var checks = HandsOnFixture.Files().WriteTo(folder.Path);
            Testbed(FakeTestbed.Commands.ToJsonString());
            console.KeyAvailable.Returns(true);
            console.Width.Returns(80);
            var typed = new Queue<char>(StartKeys.NewRun().Replace('\n', '\r') + "q");
            console.ReadKey().Returns(_ => Pressed(typed.Dequeue()));
            var environment = HandsOnEnvironment(checks, folder.Path);
            environment["TERM"] = "xterm-256color";

            await Dispatched.RunAsync(
                "hands-on",
                (seams, ct) => HandsOnTool.RunAsync(
                    [], new ToolSeams(runner, "/repo", timeline.Clock, environment.GetValueOrDefault, output, log) { Say = seams.Say, Ink = new Ink(true) }, console, new FakeHandsOnGit(), gitHub, ct),
                log,
                TestContext.Current.CancellationToken);

            output.ToString().Should().Contain("\u001b[H\r \u001b[J\r\u001b[1mSession (area 1 of 2)\u001b[0m\n");
        }
        finally
        {
            folder.Dispose();
        }
    }
}
