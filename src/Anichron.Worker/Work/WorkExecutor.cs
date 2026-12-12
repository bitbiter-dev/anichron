using Anichron.Core.Work;
using Anichron.Worker.Scheduling;
using Anichron.Worker.Settings;
using Microsoft.Extensions.Options;
using NodaTime;

namespace Anichron.Worker.Work;

public sealed partial class WorkExecutor(
    IWorkItemStore store,
    WorkHandlerRegistry registry,
    WorkerState workerState,
    WorkerStop workerStop,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptions<WorkerSettings> options,
    ILogger<WorkExecutor> logger) : BackgroundService
{
    private readonly WorkerSettings settings = options.Value;
    private readonly string claimant = WorkerName.Of(options.Value, Environment.MachineName);
    private readonly OutageLog outage = new(logger, "Claiming or finishing work");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var stopping = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, workerStop.GivenUpToken);
        var claiming = RecurringWork.RunAsync(
            DrainOrLogAsync, TimeSpan.FromSeconds(settings.WorkPollIntervalSeconds), timeProvider, stopping.Token);
        await claiming.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (workerStop.GivenUp is null)
            await claiming;
    }

    private Duration Lease => Duration.FromSeconds(settings.WorkLeaseSeconds);

    private TimeSpan GraceAfter => TimeSpan.FromSeconds(settings.WorkCancelGraceSeconds);

    private Instant Now => Instant.FromDateTimeOffset(timeProvider.GetUtcNow());

    private async Task DrainOrLogAsync(CancellationToken stopping)
    {
        try
        {
            while (await ClaimAsync(stopping) is ({ } work, var claimedAt))
                await RunAsync(work, claimedAt, stopping);
        }
        catch (Exception ex) when (!stopping.IsCancellationRequested)
        {
            outage.Failed(ex);
        }
    }

    private async Task<(ClaimedWork? Work, DateTimeOffset At)> ClaimAsync(CancellationToken stopping)
    {
        var at = timeProvider.GetUtcNow();
        var work = await store.ClaimAsync(claimant, workerState.ResolvedUserId, Instant.FromDateTimeOffset(at), Lease, stopping);
        outage.Succeeded();
        return (work, at);
    }

    private async Task RunAsync(ClaimedWork work, DateTimeOffset claimedAt, CancellationToken stopping)
    {
        using var selfStop = new CancellationTokenSource(SelfStopAfterSince(claimedAt), timeProvider);
        using var running = CancellationTokenSource.CreateLinkedTokenSource(stopping, selfStop.Token);
        using var done = new CancellationTokenSource();
        using var graceEnded = new CancellationTokenSource();
        await using var grace = new CancelGrace(GraceAfter, timeProvider, graceEnded);
        await using var selfStopped = selfStop.Token.Register(() => grace.Start(GiveUpTrigger.SelfStop));
        var progress = new WorkProgressSink();
        var scope = scopeFactory.CreateAsyncScope();
        var heartbeat = HeartbeatAsync(work.Attempt, progress, running, selfStop, grace, graceEnded.Token, done.Token);
        var handler = Task.Run(
            () => registry.RunAsync(work, scope.ServiceProvider, progress, running.Token), CancellationToken.None);

        var outlasted = await Task.WhenAny(handler, Task.Delay(Timeout.InfiniteTimeSpan, graceEnded.Token)) != handler;
        WorkResult? result = null;
        Exception? failure = null;
        if (!outlasted)
        {
            await using (scope)
            {
                try
                {
                    result = await handler;
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            }
        }

        await done.CancelAsync();
        var lastHeartbeat = await heartbeat;
        if (outlasted)
        {
            GiveUp(work, grace.Trigger);
            stopping.ThrowIfCancellationRequested();
        }
        else if (lastHeartbeat == HeartbeatOutcome.Lost)
        {
            Log.Fenced(logger, work.Attempt.Id);
        }
        else if (selfStop.IsCancellationRequested)
        {
            Log.SelfStopped(logger, work.Attempt.Id);
        }
        else if (lastHeartbeat == HeartbeatOutcome.CancelRequested && failure is null or OperationCanceledException)
        {
            await store.CancelAsync(
                work.Attempt, progress.Snapshot, WorkJson.SerializeResult(result), Now, CancellationToken.None);
            Log.Cancelled(logger, work.Attempt.Id);
        }
        else if (failure is null)
        {
            await store.SucceedAsync(
                work.Attempt, progress.Snapshot, WorkJson.SerializeResult(result), Now, CancellationToken.None);
        }
        else if (failure is OperationCanceledException && stopping.IsCancellationRequested)
        {
            await store.ReleaseAsync(work.Attempt, Now, CancellationToken.None);
            Log.Released(logger, work.Attempt.Id);
            stopping.ThrowIfCancellationRequested();
        }
        else
        {
            await store.FailAsync(
                work.Attempt, progress.Snapshot, $"{failure.GetType().Name}: {failure.Message}", Now, CancellationToken.None);
            Log.Failed(logger, work.Attempt.Id, work.Kind, failure);
        }
    }

    private void GiveUp(ClaimedWork work, GiveUpTrigger trigger)
    {
        Log.GaveUp(logger, work.Attempt.Id, work.Kind, GraceAfter.TotalSeconds, trigger);
        workerStop.GiveUp(work.Attempt.Id);
    }

    private TimeSpan SelfStopAfterSince(DateTimeOffset sentAt)
        => TimeSpan.FromTicks(Math.Max(0, (settings.SelfStopAfter() - (timeProvider.GetUtcNow() - sentAt)).Ticks));

    private async Task<HeartbeatOutcome> HeartbeatAsync(
        WorkAttempt attempt, WorkProgressSink progress, CancellationTokenSource running, CancellationTokenSource selfStop,
        CancelGrace grace, CancellationToken graceEnded, CancellationToken done)
    {
        var interval = TimeSpan.FromSeconds(settings.WorkHeartbeatSeconds);
        var outcome = HeartbeatOutcome.Held;
        while (!done.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(interval, timeProvider, done);
            }
            catch (OperationCanceledException) when (done.IsCancellationRequested)
            {
                break;
            }

            try
            {
                var (beat, sentAt) = await SendHeartbeatAsync(attempt, progress, interval, graceEnded);
                selfStop.CancelAfter(SelfStopAfterSince(sentAt));
                if (beat != HeartbeatOutcome.Held)
                {
                    grace.Start(beat == HeartbeatOutcome.Lost ? GiveUpTrigger.LostLease : GiveUpTrigger.CancelRequest);
                    await running.CancelAsync();
                }

                if (beat == HeartbeatOutcome.Lost)
                    return beat;
                outcome = beat;
            }
            catch (OperationCanceledException) when (graceEnded.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                Log.HeartbeatFailed(logger, attempt.Id, ex);
            }
        }

        return outcome;
    }

    private async Task<(HeartbeatOutcome Outcome, DateTimeOffset SentAt)> SendHeartbeatAsync(
        WorkAttempt attempt, WorkProgressSink progress, TimeSpan interval, CancellationToken graceEnded)
    {
        using var timeout = new CancellationTokenSource(interval, timeProvider);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, graceEnded);
        var sentAt = timeProvider.GetUtcNow();
        var beat = await store.HeartbeatAsync(attempt, progress.Snapshot, Instant.FromDateTimeOffset(sentAt), Lease, limit.Token)
            .WaitAsync(limit.Token);
        return (beat, sentAt);
    }

    /// <summary>
    /// The grace a cancelled attempt's handler has to stop, timed from the first trigger; a later one does not restart it.
    /// </summary>
    /// <param name="after">The grace.</param>
    /// <param name="timeProvider">Times the grace.</param>
    /// <param name="ended">Cancelled once the grace has passed.</param>
    private sealed class CancelGrace(TimeSpan after, TimeProvider timeProvider, CancellationTokenSource ended) : IAsyncDisposable
    {
        private readonly Lock gate = new();
        private ITimer? timer;

        /// <summary>What started the grace; read only once it has passed.</summary>
        public GiveUpTrigger Trigger { get; private set; }

        public void Start(GiveUpTrigger trigger)
        {
            lock (gate)
            {
                if (timer is not null)
                    return;
                Trigger = trigger;
                timer = timeProvider.CreateTimer(_ => ended.Cancel(), null, after, Timeout.InfiniteTimeSpan);
            }
        }

        public async ValueTask DisposeAsync()
        {
            ITimer? started;
            lock (gate)
                started = timer;
            if (started is not null)
                await started.DisposeAsync();
        }
    }

    private enum GiveUpTrigger
    {
        CancelRequest = 0,
        SelfStop = 1,
        LostLease = 2,
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Critical, Message = "Work item {Id} ({Kind}) did not stop within {GraceSeconds} s after {Trigger}. This Worker gave it up, wrote nothing more about it, and stops; its restart policy must start it again.")]
        public static partial void GaveUp(ILogger logger, Guid id, Core.Domain.WorkKind kind, double graceSeconds, GiveUpTrigger trigger);

        [LoggerMessage(Level = LogLevel.Error, Message = "Work item {Id} ({Kind}) failed.")]
        public static partial void Failed(ILogger logger, Guid id, Core.Domain.WorkKind kind, Exception ex);

        [LoggerMessage(Level = LogLevel.Information, Message = "Work item {Id} was handed back to the queue at shutdown.")]
        public static partial void Released(ILogger logger, Guid id);

        [LoggerMessage(Level = LogLevel.Information, Message = "Work item {Id} was cancelled at an admin's request.")]
        public static partial void Cancelled(ILogger logger, Guid id);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Work item {Id} is no longer held by this attempt (its lease was recovered, or the item was deleted with its storage config); this attempt stopped and wrote nothing more.")]
        public static partial void Fenced(ILogger logger, Guid id);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Work item {Id} stopped itself: no heartbeat reached the database for half a lease, so its lease may already be recovered by another Worker; this attempt wrote nothing more.")]
        public static partial void SelfStopped(ILogger logger, Guid id);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Heartbeat for work item {Id} failed; will retry.")]
        public static partial void HeartbeatFailed(ILogger logger, Guid id, Exception ex);
    }
}
