using Anichron.Tools.Processes;
using Anichron.Tools.Slots;
using Anichron.Tools.Terminal;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Slots;

public sealed class SlotsToolTests : IAsyncDisposable
{
    private const string Repaint = "\u001b[H\r \u001b[J\r";
    private const string Empty = "HEAVY  0 of 3 in use, 0 waiting\n\nLIGHT  0 of 4 in use, 0 waiting\n\nLAND  0 of 1 in use, 0 waiting\n";

    private readonly QueueScene land = new(MachineLock.Land);
    private readonly StringWriter output = new();
    private readonly IConsole console = Substitute.For<IConsole>();
    private readonly ScriptedRunner runner;

    public SlotsToolTests()
    {
        console.Width.Returns(80);
        runner = new ScriptedRunner(call => ScriptedRunner.Ok(call.Arguments[^1] switch
        {
            "anichron.heavySlots" => "3\n",
            "anichron.lightSlots" => "4\n",
            _ => $"{land.Common}\n",
        }));
    }

    public async ValueTask DisposeAsync()
    {
        await land.DisposeAsync();
        await output.DisposeAsync();
    }

    private async Task<int> RunAsync(CancellationToken ct, params string[] arguments)
    {
        using var own = new SceneRun(land.NewProcess(), land.Running, () => { });
        return await SlotsTool.RunAsync(
            arguments, new ToolSeams(runner, "/repo", land.Clock, _ => null, output, TextWriter.Null), console, own, ct);
    }

    [Fact]
    public async Task WithoutArguments_TheBoardIsShownOnce_WithTheSlotsTheCloneSets()
    {
        await land.JoinAsync("scripts/land.sh");

        (await RunAsync(TestContext.Current.CancellationToken)).Should().Be(0);

        output.ToString().Should().Be(
            "\nHEAVY  0 of 3 in use, 0 waiting\n\nLIGHT  0 of 4 in use, 0 waiting\n\nLAND  1 of 1 in use, 0 waiting\n  ● scripts/land.sh  101-work  for 0m 00s\n");
    }

    [Fact]
    public Task AWatch_RepaintsEveryTwoSeconds_UntilASignal() => WatchAsync(Repaint);

    [Fact]
    public Task AWatchIntoAFile_AddsEachBoard()
    {
        console.IsOutputRedirected.Returns(true);

        return WatchAsync("\n");
    }

    private async Task WatchAsync(string before)
    {
        using var signal = new CancellationTokenSource();
        var watch = Task.FromResult(0);
        await QueueScene.StepAsync(() => watch = Dispatched.RunAsync("slots", (_, ct) => RunAsync(ct, "--watch"), TextWriter.Null, signal.Token));
        output.ToString().Should().Be(before + Empty);

        await land.AdvanceAsync(1.9);
        output.ToString().Should().Be(before + Empty);
        await land.AdvanceAsync(0.1);
        output.ToString().Should().Be(before + Empty + before + Empty);

        await QueueScene.StepAsync(signal.Cancel);
        (await watch).Should().Be(Dispatched.SignalCode);
    }

    [Theory]
    [InlineData("now")]
    [InlineData("--watch", "now")]
    public async Task AnotherArgument_IsAUsageError(params string[] arguments)
    {
        var run = () => RunAsync(TestContext.Current.CancellationToken, arguments);

        (await run.Should().ThrowAsync<ToolStopException>().WithMessage("usage: scripts/slots.sh [--watch]")).Which.ExitCode.Should().Be(2);
        output.ToString().Should().BeEmpty();
    }
}
