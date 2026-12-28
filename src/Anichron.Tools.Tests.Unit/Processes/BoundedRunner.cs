using Anichron.Testing.Time;
using Anichron.Tools.Processes;
using System.Globalization;

namespace Anichron.Tools.Tests.Unit.Processes;

/// <summary>
/// Real processes that no test leaves running: one that outlives the silence limit is stopped with every process it
/// started, and disposal stops all that still run. Dispose it before the folder they work in.
/// </summary>
/// <param name="clock">Measures the limit.</param>
internal sealed class BoundedRunner(TimeProvider clock) : IProcessRunner, IAsyncDisposable
{
    private readonly ProcessRunner runner = new();
    private readonly ScratchDirectory ids = new(Path.GetTempPath(), "bounded-runner-");
    private readonly CancellationTokenSource disposal = new();
    private readonly Lock gate = new();
    private readonly List<(Task Run, ProcessGroup Group)> started = [];
    private bool disposed;

    /// <summary>Initializes a new instance of the <see cref="BoundedRunner"/> class on the real clock.</summary>
    public BoundedRunner()
        : this(TimeProvider.System)
    {
    }

    public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, string workingDirectory, CancellationToken ct)
        => BoundedAsync(fileName, arguments, (leader, led, stop) => runner.RunAsync(leader, led, workingDirectory, stop), ct);

    public Task<ProcessResult> RunAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, string standardInput, CancellationToken ct)
        => BoundedAsync(fileName, arguments, (leader, led, stop) => runner.RunAsync(leader, led, workingDirectory, standardInput, stop), ct);

    public Task<int> StreamAsync(
        string fileName, IReadOnlyList<string> arguments, string workingDirectory, TextWriter output, CancellationToken ct)
        => BoundedAsync(fileName, arguments, (leader, led, stop) => runner.StreamAsync(leader, led, workingDirectory, output, stop), ct);

    public Task<int> StreamAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        TextWriter output,
        CancellationToken ct)
        => BoundedAsync(fileName, arguments, (leader, led, stop) => runner.StreamAsync(leader, led, workingDirectory, environment, output, stop), ct);

    public Task<int> RunAttachedAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        CancellationToken ct)
        => BoundedAsync(fileName, arguments, (leader, led, stop) => runner.RunAttachedAsync(leader, led, workingDirectory, environment, stop), ct);

    public Task<int> RunUntilItStopsAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string> environment,
        TextWriter? output,
        CancellationToken ct)
        => BoundedAsync(fileName, arguments, (leader, led, stop) => runner.RunUntilItStopsAsync(leader, led, workingDirectory, environment, output, stop), ct);

    public async ValueTask DisposeAsync()
    {
        lock (gate)
        {
            if (disposed)
                return;
            disposed = true;
        }

        await disposal.CancelAsync();
        var stops = Task.WhenAll(started.Select(StoppedAsync));
        await stops.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        disposal.Dispose();
        ids.Dispose();
        await stops;
    }

    private static async Task StoppedAsync((Task Run, ProcessGroup Group) process)
    {
        await Task.WhenAny(process.Run);
        await process.Group.StopAsync();
    }

    private Task<T> BoundedAsync<T>(
        string fileName, IReadOnlyList<string> arguments, Func<string, IReadOnlyList<string>, CancellationToken, Task<T>> start, CancellationToken ct)
    {
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            var group = new ProcessGroup(Path.Combine(ids.Path, started.Count.ToString(CultureInfo.InvariantCulture)));
            var run = StoppedAtTheLimitAsync(stop => start(ProcessGroup.Leader, group.Leading(fileName, arguments), stop), group, ct);
            started.Add((run, group));
            return run;
        }
    }

    private async Task<T> StoppedAtTheLimitAsync<T>(Func<CancellationToken, Task<T>> start, ProcessGroup group, CancellationToken ct)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var run = start(stop.Token);
        try
        {
            return await run.WaitAsync(Timeline.DefaultSilenceLimit, clock, disposal.Token);
        }
        catch (Exception outlived) when (!run.IsCompleted)
        {
            try
            {
                await stop.CancelAsync();
                using var limit = new CancellationTokenSource(Timeline.DefaultSilenceLimit);
                while (!run.IsCompleted)
                {
                    limit.Token.ThrowIfCancellationRequested();
                    group.Kill();
                    await Task.WhenAny(run, Task.Delay(ProcessGroup.Poll, CancellationToken.None));
                }

                await group.StopAsync();
            }
            catch (Exception unstopped)
            {
                throw new AggregateException(outlived, unstopped);
            }

            throw;
        }
        finally
        {
            group.ForgetIfEmpty();
        }
    }
}
