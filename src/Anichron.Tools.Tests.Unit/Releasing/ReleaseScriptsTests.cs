using Anichron.Tools.Processes;
using Anichron.Tools.Releasing;
using Anichron.Tools.Terminal;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Releasing;

public sealed class ReleaseScriptsTests : IAsyncDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly StringWriter output = new();
    private readonly ScriptedRunner runner;
    private readonly ReleaseScripts scripts;
    private ProcessResult answer = ScriptedRunner.Ok("");

    public ReleaseScriptsTests()
    {
        runner = new ScriptedRunner(_ => answer);
        scripts = new ReleaseScripts(runner, "/repo", output, new Ink(false));
    }

    public ValueTask DisposeAsync() => output.DisposeAsync();

    [Theory]
    [InlineData(null, "/repo/scripts/release-images.sh abc")]
    [InlineData("1.0.0", "/repo/scripts/release-images.sh --version 1.0.0 abc")]
    public async Task Images_GiveTheirShaTagAndDigests(string? version, string call)
    {
        answer = ScriptedRunner.Ok("mira/api\tsha-abc\tsha256:1\nmira/worker\tsha-abc\tsha256:2\n");

        (await scripts.ImagesAsync("abc", version, Ct)).Should().Be(new ImagesAnswer(new PublishedImages("sha-abc", "mira/api@sha256:1, mira/worker@sha256:2"), ""));

        runner.Calls.Should().ContainSingle().Which.Line.Should().Be(call);
        runner.Calls[0].WorkingDirectory.Should().Be("/repo");
    }

    [Fact]
    public async Task ImagesThatCannotBeReleased_GiveTheReason()
    {
        answer = new ProcessResult(1, "", "not published\n");

        (await scripts.ImagesAsync("abc", null, Ct)).Should().Be(new ImagesAnswer(null, "not published"));
    }

    [Fact]
    public async Task Floor_IsReadFromTheHandsOnTool()
    {
        answer = ScriptedRunner.Ok(/*lang=json,strict*/ """[{"commit":"abc","findings":["a"],"unanswered":[]}]""");

        (await scripts.FloorAsync(Ct)).Should().BeEquivalentTo([new FloorReport("abc", ["a"], [])]);
        runner.Calls.Should().ContainSingle().Which.Line.Should().Be("/repo/scripts/hands-on.sh floor");
    }

    [Fact]
    public async Task AFloorThatFails_Stops()
    {
        answer = new ProcessResult(1, "", "bad checks\n");

        await FluentActions.Awaiting(() => scripts.FloorAsync(Ct))
            .Should().ThrowAsync<ToolStopException>().WithMessage("scripts/hands-on.sh floor failed: bad checks");
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(3, "1 of 2 passed.\n")]
    public async Task OpenChecks_AreTheHandsOnStatus_UnlessAllPassed(int exitCode, string? open)
    {
        answer = new ProcessResult(exitCode, "1 of 2 passed.\n", "");

        (await scripts.OpenChecksAsync("abc", Ct)).Should().Be(open);

        runner.Calls.Should().ContainSingle().Which.Line.Should().Be("/repo/scripts/hands-on.sh status abc");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task AHandsOnStatusThatFails_Stops(int exitCode)
    {
        answer = new ProcessResult(exitCode, "", "git has no commit abc\n");

        await FluentActions.Awaiting(() => scripts.OpenChecksAsync("abc", Ct))
            .Should().ThrowAsync<ToolStopException>().WithMessage("scripts/hands-on.sh status failed: git has no commit abc");
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task TheScenarios_RunOnExactlyTheseImages(int exitCode, bool passed)
    {
        answer = new ProcessResult(exitCode, "shown\n", "");

        (await scripts.CheckScenariosAsync(new PublishedImages("sha-abc", "mira/anichron-worker@sha256:2, mira/anichron-api@sha256:1"), Ct)).Should().Be(passed);

        runner.Calls.Should().ContainSingle().Which.Line.Should()
            .Be("/repo/scripts/testbed.sh check mira/anichron-api@sha256:1 mira/anichron-worker@sha256:2");
        output.ToString().Should().Be("shown\n");
    }

    [Fact]
    public async Task TheScenarios_DoNotRunWithoutBothImages()
    {
        await FluentActions.Awaiting(() => scripts.CheckScenariosAsync(new PublishedImages("sha-abc", "mira/anichron-api@sha256:1"), Ct))
            .Should().ThrowAsync<InvalidOperationException>();

        runner.Calls.Should().BeEmpty();
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task TheStackAndTheSignature_ShowWhatTheirScriptsPrint(int exitCode, bool succeeded)
    {
        answer = new ProcessResult(exitCode, "shown\n", "");

        (await scripts.StartStackAsync("sha-abc", Ct)).Should().Be(succeeded);
        (await scripts.StopStackAsync(Ct)).Should().Be(succeeded);
        (await scripts.IsSignedAsync("v1.0.0", Ct)).Should().Be(succeeded);

        runner.Calls.Select(call => call.Line).Should().Equal(
            "env ANICHRON_COLOR= /repo/scripts/release-stack.sh start sha-abc",
            "env ANICHRON_COLOR= /repo/scripts/release-stack.sh stop",
            "env ANICHRON_COLOR= /repo/scripts/release-signature.sh v1.0.0");
        output.ToString().Should().Be("shown\nshown\nshown\n");
    }

    [Fact]
    public async Task OnATerminal_AScriptIsToldToColour()
    {
        await new ReleaseScripts(runner, "/repo", output, new Ink(true)).StopStackAsync(Ct);

        runner.Calls.Should().ContainSingle().Which.Line.Should().Be("env ANICHRON_COLOR=1 /repo/scripts/release-stack.sh stop");
    }
}
