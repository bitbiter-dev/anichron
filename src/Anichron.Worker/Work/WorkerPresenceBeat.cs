using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Scheduling;
using Anichron.Worker.Settings;
using Microsoft.Extensions.Options;
using NodaTime;

namespace Anichron.Worker.Work;

/// <summary>
/// Records on every poll that this Worker runs, whose configs it serves and whether its proxy disk is short of space,
/// for a lease; at a graceful stop, that it no longer runs. Once this Worker gives up an item, it beats no more and records the stop with the item at
/// once, until the process exits. It records one stop.
/// </summary>
/// <param name="store">Writes the Worker's row.</param>
/// <param name="disk">Measures the proxy disk.</param>
/// <param name="workerState">Names the user a per-user Worker serves.</param>
/// <param name="workerStop">Runs the beats until the host stops or this Worker gives up an item, and names that item.</param>
/// <param name="timeProvider">Supplies the time and the poll timer.</param>
/// <param name="options">Supplies the poll interval and the lease.</param>
/// <param name="logger">Logs an outage and a stop that was not recorded.</param>
internal sealed partial class WorkerPresenceBeat(
    IWorkerPresenceStore store,
    ProxyDisk disk,
    WorkerState workerState,
    WorkerStop workerStop,
    TimeProvider timeProvider,
    IOptions<WorkerSettings> options,
    ILogger<WorkerPresenceBeat> logger) : BackgroundService
{
    private readonly WorkerSettings settings = options.Value;
    private readonly string name = WorkerName.Of(options.Value, Environment.MachineName);
    private readonly OutageLog outage = new(logger, "Recording that this Worker runs");
    private readonly OutageLog measuring = new(logger, "Measuring the proxy disk");
    private CancellationToken shutdown;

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

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        shutdown = cancellationToken;
        return base.StopAsync(cancellationToken);
    }

    private async Task RecordStopAsync()
    {
        try
        {
            await store.StopAsync(name, Now, workerStop.GivenUp, shutdown);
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
                new WorkerBeat(
                    name, workerState.ResolvedUserId, now, now + Duration.FromSeconds(settings.WorkLeaseSeconds), ShortOfSpaceFreeBytes()),
                stopping);
            outage.Succeeded();
        }
        catch (Exception ex) when (!stopping.IsCancellationRequested)
        {
            outage.Failed(ex);
        }
    }

    private long? ShortOfSpaceFreeBytes()
    {
        try
        {
            var space = disk.Measure();
            measuring.Succeeded();
            return space.IsShort ? space.FreeBytes : null;
        }
        catch (Exception ex)
        {
            measuring.Failed(ex);
            return null;
        }
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Warning, Message = "Recording that this Worker stopped failed; it shows as running until its last beat expires.")]
        public static partial void StopNotRecorded(ILogger logger, Exception ex);
    }
}
