using Anichron.Testing.Time;

namespace Anichron.Tools.Tests.Unit.Verification;

/// <summary>A check of a <see cref="VerifyScene"/> that runs until the test ends it, or a signal does.</summary>
internal sealed class HeldCheck
{
    private readonly TaskCompletionSource<TextWriter> started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource signalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource<int> end = new();

    /// <summary>Whether it still runs after a signal, as a process that cleans up does.</summary>
    public bool OutlastsTheSignal { get; init; }

    public async Task<int> RunAsync(TextWriter output, CancellationToken ct)
    {
        started.SetResult(output);
        await using var registration = ct.Register(() =>
        {
            signalled.SetResult();
            if (!OutlastsTheSignal)
                end.TrySetCanceled(ct);
        });
        var exitCode = await end.Task.WaitAsync(CancellationToken.None);
        ct.ThrowIfCancellationRequested();
        return exitCode;
    }

    /// <summary>Waits until its process has started; its output. The run may still be starting other checks.</summary>
    public Task<TextWriter> StartedAsync() => started.Task.WaitAsync(Timeline.DefaultSilenceLimit, TestContext.Current.CancellationToken);

    /// <summary>Waits until it was asked to stop.</summary>
    public Task SignalledAsync() => signalled.Task.WaitAsync(Timeline.DefaultSilenceLimit, TestContext.Current.CancellationToken);

    /// <summary>Has it print, as it runs.</summary>
    /// <param name="text">What.</param>
    public async Task PrintsAsync(string text)
    {
        var output = await StartedAsync();
        await output.WriteAsync(text);
    }

    /// <summary>
    /// Ends it, on a thread without a synchronization context, so that a run that already waits for its checks has done all it
    /// then does once this returns. One still starting them takes the end later: <see cref="VerifyScene.SaysAsync"/> waits for that.
    /// </summary>
    /// <param name="exitCode">Its exit code.</param>
    public async Task EndAsync(int exitCode = 0)
    {
        await StartedAsync();
        await Task.Run(() => end.TrySetResult(exitCode));
    }

    /// <summary>Has its start fail, as when the machine refuses the process.</summary>
    /// <param name="error">Why.</param>
    public async Task FailAsync(Exception error)
    {
        await StartedAsync();
        await Task.Run(() => end.TrySetException(error));
    }
}
