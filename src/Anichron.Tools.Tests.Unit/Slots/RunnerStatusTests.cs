using Anichron.Testing.Time;
using Anichron.Tools.Processes;
using Anichron.Tools.Slots;
using Anichron.Tools.Tests.Unit.Processes;
using System.ComponentModel;

namespace Anichron.Tools.Tests.Unit.Slots;

public sealed class RunnerStatusTests : IAsyncDisposable
{
    private readonly Timeline timeline = new();
    private readonly IProcessRunner runner = Substitute.For<IProcessRunner>();
    private readonly RunnerStatus status;

    public RunnerStatusTests() => status = new RunnerStatus(runner, "/runner/host", "/repo", timeline.Clock);

    public ValueTask DisposeAsync() => timeline.DisposeAsync();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private void Answers(Func<CancellationToken, Task<ProcessResult>> answer)
        => runner.RunAsync("/runner/host", Arg.Is<IReadOnlyList<string>>(arguments => string.Join(' ', arguments) == "status"), "/repo", Arg.Any<CancellationToken>())
            .Returns(call => answer(call.Arg<CancellationToken>()));

    private static async Task<ProcessResult> NeverAsync(CancellationToken ct)
    {
        var ended = new TaskCompletionSource<ProcessResult>();
        await using (ct.Register(() => ended.SetCanceled(ct)))
            return await ended.Task;
    }

    [Fact]
    public async Task AnAnswer_IsAPartForEachLine()
    {
        status.Says.Should().Equal("asking for its status");
        Answers(_ => Task.FromResult(ScriptedRunner.Ok("host on\n\nbox online\n")));

        await status.AskAsync(Ct);

        status.Says.Should().Equal("host on", "box online");
    }

    [Fact]
    public async Task AFailedProgram_LeavesTheStatusUnknown()
    {
        Answers(_ => Task.FromResult(new ProcessResult(1, "host on\n", "")));

        await status.AskAsync(Ct);

        status.Says.Should().Equal("status unknown");
    }

    [Fact]
    public async Task AProgramThatDoesNotStart_LeavesTheStatusUnknown()
    {
        Answers(_ => Task.FromException<ProcessResult>(new Win32Exception(2)));

        await status.AskAsync(Ct);

        status.Says.Should().Equal("status unknown");
    }

    [Fact]
    public async Task AnAnswerThatTakesTooLong_LeavesTheStatusUnknown()
    {
        Answers(NeverAsync);

        var asked = status.AskAsync(Ct);
        timeline.Clock.Advance(TimeSpan.FromSeconds(14.9));
        status.Says.Should().Equal("asking for its status");
        timeline.Clock.Advance(TimeSpan.FromSeconds(0.1));
        await asked.WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        status.Says.Should().Equal("status unknown");
    }

    [Fact]
    public async Task ASignal_EndsTheQuestion()
    {
        using var signal = new CancellationTokenSource();
        Answers(NeverAsync);

        var asked = status.AskAsync(signal.Token);
        await signal.CancelAsync();
        var ended = async () => await asked.WaitAsync(Timeline.DefaultSilenceLimit, Ct);

        await ended.Should().ThrowAsync<OperationCanceledException>();
        status.Says.Should().Equal("asking for its status");
    }

    [Fact]
    public async Task AnotherError_IsNotHidden()
    {
        Answers(_ => Task.FromException<ProcessResult>(new InvalidOperationException("a bug")));

        await FluentActions.Awaiting(() => status.AskAsync(Ct)).Should().ThrowAsync<InvalidOperationException>();
    }
}
