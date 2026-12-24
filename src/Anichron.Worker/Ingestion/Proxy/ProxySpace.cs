namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Which of an attempt's files new proxies are made for.</summary>
internal enum ProxyPart
{
    /// <summary>The item's primary file.</summary>
    Primary = 0,

    /// <summary>A Live Photo's video.</summary>
    Video = 1,
}

/// <summary>Space on the proxy disk for one work item: what each file it admitted may still write, until released.</summary>
/// <param name="measure">Measures the proxy disk.</param>
internal sealed class ProxySpace(Func<ProxyDiskSpace> measure)
{
    private readonly Lock gate = new();
    private readonly Dictionary<(Guid AttemptId, ProxyPart Part), long> held = [];
    private bool latched;

    /// <summary>Holds <paramref name="estimatedBytes"/> for a file's proxies when they fit beside what is held already.
    /// A part already admitted is admitted again without measuring.</summary>
    /// <param name="attemptId">The attempt that makes the proxies.</param>
    /// <param name="part">The file they are made for.</param>
    /// <param name="estimatedBytes">What they are expected to take.</param>
    /// <exception cref="WaitingForSpaceException">They do not fit, or a write already ran out of space.</exception>
    public void Admit(Guid attemptId, ProxyPart part, long estimatedBytes)
    {
        lock (gate)
        {
            if (held.ContainsKey((attemptId, part)))
                return;

            if (latched || !measure().Fits(held.Values.Sum() + estimatedBytes))
                throw new WaitingForSpaceException();

            held[(attemptId, part)] = estimatedBytes;
        }
    }

    /// <summary>Frees what an attempt holds, once it finished.</summary>
    /// <param name="attemptId">The attempt.</param>
    public void Release(Guid attemptId)
    {
        lock (gate)
        {
            foreach (var key in held.Keys.Where(key => key.AttemptId == attemptId).ToArray())
                held.Remove(key);
        }
    }

    /// <summary>Notes a write that ran out of space, which free space may not show: every later file waits.</summary>
    public void Latch()
    {
        lock (gate)
            latched = true;
    }
}
