using Anichron.Worker.Scheduling;
using Anichron.Worker.Settings;
using Microsoft.Extensions.Options;
using NodaTime;

namespace Anichron.Worker.Work;

/// <summary>
/// Records on every poll that this Worker runs and whose configs it serves, for a lease; at a graceful stop,
/// that it no longer runs. Once this Worker gives up an item, it beats no more and records the stop with the item at
/// once, until the process exits. It records one stop.
/// </summary>
/// <param name="store">Writes the Worker's row.</param>
/// <param name="workerState">Names the user a per-user Worker serves.</param>
/// <param name="workerStop">Runs the beats until the host stops or this Worker gives up an item, and names that item.</param>
/// <param name="timeProvider">Supplies the time and the poll timer.</param>
/// <param name="options">Supplies the poll interval and the lease.</param>
/// <param name="logger">Logs an outage and a stop that was not recorded.</param>
public sealed partial class WorkerPresenceBeat(
    IWorkerPresenceStore store,
    WorkerState workerState,
    WorkerStop workerStop,
    TimeProvider timeProvider,
    IOptions<WorkerSettings> options,
    ILogger<WorkerPresenceBeat> logger) : BackgroundService
{
    private readonly WorkerSettings settings = options.Value;
    private readonly string name = WorkerName.Of(options.Value, Environment.MachineName);
    private readonly OutageLog outage = new(logger, "Recording that this Worker runs");
    private readonly CancellationTokenSource shutdownTimedOut = new();

    private Instant Now => Instant.FromDateTimeOffset(timeProvider.GetUtcNow());

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await workerStop.RunUntilStoppedAsync(BeatOrLogAsync, TimeSpan.FromSeconds(settings.WorkPollIntervalSeconds), stoppingToken);
        }
        finally
        {
            await RecordStopAsync();
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        await using var bridge = cancellationToken.Register(shutdownTimedOut.Cancel);
        await base.StopAsync(cancellationToken);
    }

    public override void Dispose()
    {
        shutdownTimedOut.Dispose();
        base.Dispose();
    }

    private async Task RecordStopAsync()
    {
        try
        {
            await store.StopAsync(name, Now, workerStop.GivenUp, shutdownTimedOut.Token);
        }
        catch (Exception ex)
        {
            Log.StopNotRecorded(logger, ex);
        }
    }

    private async Task BeatOrLogAsync(CancellationToken stopping)
    {
        try
        {
            var now = Now;
            await store.BeatAsync(
                new WorkerBeat(name, workerState.ResolvedUserId, now, now + Duration.FromSeconds(settings.WorkLeaseSeconds)),
                stopping);
            outage.Succeeded();
        }
        catch (Exception ex) when (!stopping.IsCancellationRequested)
        {
            outage.Failed(ex);
        }
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Warning, Message = "Recording that this Worker stopped failed; it shows as running until its last beat expires.")]
        public static partial void StopNotRecorded(ILogger logger, Exception ex);
    }
}
