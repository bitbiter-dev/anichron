using Anichron.Worker.Scheduling;
using Anichron.Worker.Settings;
using Microsoft.Extensions.Options;

namespace Anichron.Worker.Work;

/// <summary>
/// Why this Worker stops: the work item it gave up, when it gave one up. Giving one up stops the host and ends the
/// process by a deadline, whatever the host's stop is still waiting for.
/// </summary>
/// <param name="lifetime">Stops the host.</param>
/// <param name="timeProvider">Times the deadline and the recurring work.</param>
/// <param name="options">Supplies the margin the deadline is set within.</param>
/// <param name="exit">Ends the process at the deadline.</param>
public sealed class WorkerStop(
    IHostApplicationLifetime lifetime, TimeProvider timeProvider, IOptions<WorkerSettings> options, ProcessExit exit) : IDisposable
{
    private readonly CancellationTokenSource givenUp = new();
    private ITimer? deadline;

    /// <summary>The item whose handler did not stop within the cancel grace, or null.</summary>
    public Guid? GivenUp { get; private set; }

    /// <summary>Cancelled once an item is given up.</summary>
    public CancellationToken GivenUpToken => givenUp.Token;

    /// <summary>The process's exit code: non-zero once an item was given up.</summary>
    public int ExitCode => GivenUp is null ? 0 : 1;

    /// <summary>
    /// Records that this Worker gave up the item, ends the process half the give-up margin later, and stops the host.
    /// Only the first item given up counts.
    /// </summary>
    /// <param name="itemId">The item.</param>
    public void GiveUp(Guid itemId)
    {
        if (deadline is not null)
            return;
        GivenUp = itemId;
        deadline = timeProvider.CreateTimer(_ => Exit(), null, options.Value.GiveUpMargin() / 2, Timeout.InfiniteTimeSpan);
        givenUp.Cancel();
        lifetime.StopApplication();
    }

    /// <summary>
    /// Runs the work at once and again every interval until the host stops or an item is given up. A stop for a given-up
    /// item ends it normally; the host's stop, or a failure while stopping, ends it with that cancellation or failure.
    /// </summary>
    /// <param name="work">The work, given the token that ends it.</param>
    /// <param name="interval">The wait between two runs.</param>
    /// <param name="stoppingToken">The host's stop.</param>
    public async Task RunUntilStoppedAsync(Func<CancellationToken, Task> work, TimeSpan interval, CancellationToken stoppingToken)
    {
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, givenUp.Token);
        var running = RecurringWork.RunAsync(work, interval, timeProvider, stopping.Token);
        await running.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (GivenUp is null)
            await running;
    }

    public void Dispose() => givenUp.Dispose();

    private void Exit() => exit(ExitCode);
}
