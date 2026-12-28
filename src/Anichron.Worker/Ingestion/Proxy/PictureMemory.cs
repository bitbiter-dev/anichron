using Anichron.Worker.Settings;
using Microsoft.Extensions.Options;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>The memory all picture decodes of this Worker share, given out strictly in the order they ask.</summary>
/// <param name="options">The allowance.</param>
internal sealed class PictureMemory(IOptions<WorkerSettings> options)
{
    private readonly long allowance = options.Value.PictureMemoryBytes();
    private readonly Lock gate = new();
    private readonly LinkedList<Request> waiting = [];
    private long free = options.Value.PictureMemoryBytes();

    /// <summary>
    /// Waits until everyone who asked before has theirs and <paramref name="estimatedBytes"/> are free. An estimate over
    /// the allowance takes all of it, so that picture decodes alone.
    /// </summary>
    /// <param name="estimatedBytes">What decoding the picture is expected to take.</param>
    /// <param name="ct">Gives up the wait.</param>
    /// <returns>The reservation, returned by disposing it.</returns>
    public async Task<IDisposable> ReserveAsync(long estimatedBytes, CancellationToken ct)
    {
        var granted = new TaskCompletionSource<IDisposable>(TaskCreationOptions.RunContinuationsAsynchronously);
        var request = new Request(Math.Min(estimatedBytes, allowance), granted);
        lock (gate)
        {
            waiting.AddLast(request);
            GrantFromTheHead();
        }

        await using var giveUp = ct.Register(() => GiveUp(request, ct));
        return await granted.Task;
    }

    private void GiveUp(Request request, CancellationToken ct)
    {
        lock (gate)
        {
            waiting.Remove(request);
            request.Granted.TrySetCanceled(ct);
            GrantFromTheHead();
        }
    }

    private void Return(long bytes)
    {
        lock (gate)
        {
            free += bytes;
            GrantFromTheHead();
        }
    }

    private void GrantFromTheHead()
    {
        while (waiting.First?.Value is { } head && head.Bytes <= free)
        {
            waiting.RemoveFirst();
            free -= head.Bytes;
            head.Granted.SetResult(new Reservation(this, head.Bytes));
        }
    }

    private sealed record Request(long Bytes, TaskCompletionSource<IDisposable> Granted);

    private sealed class Reservation(PictureMemory memory, long bytes) : IDisposable
    {
        private long held = bytes;

        public void Dispose() => memory.Return(Interlocked.Exchange(ref held, 0));
    }
}
