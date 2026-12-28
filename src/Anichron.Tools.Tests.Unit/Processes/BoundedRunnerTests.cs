using Anichron.Testing.Time;
using Anichron.Tools.Processes;
using Microsoft.Extensions.Time.Testing;

namespace Anichron.Tools.Tests.Unit.Processes;

public sealed class BoundedRunnerTests : IAsyncLifetime
{
    /// <summary>Starts a child, names both processes in <c>started</c>, and waits for the child.</summary>
    private const string parentAndChild = "sleep 1000 & echo $$ $! >naming; mv naming started; wait";

    private readonly ScratchDirectory scratch = new(Path.GetTempPath(), "bounded-runner-tests-");
    private readonly FakeTimeProvider clock = new();
    private readonly ProcessRunner beside = new();
    private readonly BoundedRunner runner;
    private string[] processes = [];

    public BoundedRunnerTests() => runner = new BoundedRunner(clock);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await runner.DisposeAsync();
        if (processes.Length > 0)
            await BesideAsync($"kill -9 {string.Join(' ', processes)} 2>/dev/null");
        scratch.Dispose();
    }

    private async Task<string> BesideAsync(string script)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(Timeline.DefaultSilenceLimit);
        return (await beside.RunAsync("sh", ["-c", script], scratch.Path, limit.Token)).StandardOutput;
    }

    private Task<ProcessResult> ShAsync(string script) => runner.RunAsync("sh", ["-c", script], scratch.Path, Ct);

    private async Task StartedAsync()
        => processes = (await BesideAsync("until [ -e started ]; do sleep 0.05; done; cat started")).Split([' ', '\n'], StringSplitOptions.RemoveEmptyEntries);

    private async Task<IEnumerable<string>> StillRunningAsync()
        => (await BesideAsync($"ps -o pid=,stat= -p {string.Join(',', processes)}")).Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Where(line => !line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1].StartsWith('Z'));

    [Fact]
    public async Task AProcessThatOutlivesTheLimit_HasExitedWithItsChild_OnceTheRunThrows()
    {
        var run = ShAsync(parentAndChild);
        await StartedAsync();
        (await StillRunningAsync()).Should().HaveCount(2);

        clock.Advance(Timeline.DefaultSilenceLimit);

        (await Task.WhenAny(run).WaitAsync(Timeline.DefaultSilenceLimit, Ct)).Exception!.InnerException.Should().BeOfType<TimeoutException>();
        (await StillRunningAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task AProcessNobodyAwaited_HasExitedWithItsChild_OnceTheRunnerIsDisposed()
    {
        _ = ShAsync(parentAndChild);
        await StartedAsync();
        (await StillRunningAsync()).Should().HaveCount(2);

        await runner.DisposeAsync();

        (await StillRunningAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task AChildWhoseParentHasEnded_IsStoppedToo()
    {
        await ShAsync("sleep 1000 >/dev/null 2>&1 & echo $! >started").WaitAsync(Timeline.DefaultSilenceLimit, Ct);
        await StartedAsync();
        (await StillRunningAsync()).Should().ContainSingle();

        await runner.DisposeAsync();

        (await StillRunningAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task AProcessThatIgnoresTerm_IsStoppedToo()
    {
        _ = runner.RunUntilItStopsAsync("sh", ["-c", $"trap '' TERM; {parentAndChild}"], scratch.Path, new Dictionary<string, string>(), null, Ct);
        await StartedAsync();

        await runner.DisposeAsync();

        (await StillRunningAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task ADisposedRunner_StartsNothing()
    {
        await runner.DisposeAsync();

        await FluentActions.Awaiting(() => ShAsync("true")).Should().ThrowAsync<ObjectDisposedException>();
    }
}
