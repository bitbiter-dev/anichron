using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit.Processes;

/// <summary>An <see cref="ExpectTurns"/> without a queue, which counts the work it runs.</summary>
internal sealed class ExpectedTurns
{
    /// <summary>How many it ran.</summary>
    public int Works { get; private set; }

    /// <summary>Whether one runs now.</summary>
    public bool Expecting { get; private set; }

    /// <summary>Called once the work has ended.</summary>
    public Action Ended { get; set; } = () => { };

    public async Task<int> RunAsync(Func<CancellationToken, Task<int>> work, CancellationToken ct)
    {
        Works++;
        Expecting = true;
        try
        {
            return await work(ct);
        }
        finally
        {
            Expecting = false;
            Ended();
        }
    }
}
