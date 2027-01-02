namespace Anichron.Tools.Land;

/// <summary>A run that has not ended.</summary>
/// <param name="Name">What the tool's own lines call its workflow.</param>
/// <param name="Id">The run.</param>
internal sealed record UnfinishedRun(string Name, long Id);

/// <summary>Finds the CI and CodeQL runs of one pushed head, and follows the ready ones until they end.</summary>
/// <param name="gitHub">GitHub, through <c>gh</c>.</param>
/// <param name="calls">Asks it.</param>
/// <param name="deadline">How long to wait for them.</param>
/// <param name="clock">Every clock read and wait.</param>
/// <param name="poll">The wait between two looks for a run not listed yet.</param>
/// <param name="sha">The pushed head.</param>
internal sealed class ReadyRuns(IGitHub gitHub, GitHubCalls calls, Deadline deadline, TimeProvider clock, TimeSpan poll, string sha)
{
    /// <summary>The runs the head had as a draft: one can share its second with the ready event.</summary>
    private readonly HashSet<long> draftRuns = [];

    /// <summary>Whether a run this landing started may not be listed by GitHub yet.</summary>
    public bool MayBeUnlisted { get; set; }

    /// <summary>Waits until the draft's run of <paramref name="workflow"/> on the pushed head exists.</summary>
    /// <param name="workflow">The workflow file name.</param>
    /// <param name="ct">A signal.</param>
    public Task<bool> AwaitDraftRunAsync(string workflow, CancellationToken ct)
        => deadline.PollAsync(
            async () =>
            {
                var runs = await ListAsync(workflow, null, ct);
                draftRuns.UnionWith(runs.Select(run => run.DatabaseId));
                return runs.Count > 0 ? Polled.Ended(true) : Polled.Pending<bool>();
            },
            async () =>
            {
                await SayAsync($"{workflow} never started on {sha}");
                return false;
            },
            ct);

    /// <summary>Waits for both ready runs, until both succeeded (<c>null</c>), one cannot, or the time is up. After a failed job it still looks <see cref="LandingStop.LateRuns"/> long for a run not listed yet, or until GitHub refuses a call.</summary>
    /// <param name="since">When the PR became ready; an older run is none of them. <c>null</c> when a push alone started them.</param>
    /// <param name="ct">A signal.</param>
    public async Task<StopReason?> AwaitReadyRunsAsync(DateTimeOffset? since, CancellationToken ct)
    {
        var ci = new FollowedRun(this, AwaitedWorkflows.Ci, since);
        var codeQl = new FollowedRun(this, AwaitedWorkflows.CodeQl, since);
        if (!await LookUntilAsync(deadline, () => ci.Outcome is { Succeeded: false } || codeQl.Outcome is { Succeeded: false } || (ci.Outcome is not null && codeQl.Outcome is not null)))
            return new StopReason(Standing(run => run.TimedOut));
        if (ci.Outcome is { Succeeded: true } && codeQl.Outcome is { Succeeded: true })
            return null;
        if (ci.Outcome is not { Failed: true } && codeQl.Outcome is not { Failed: true })
            return new StopReason(Standing(run => run.Unfinished));

        if (MayBeUnlisted)
            await LookForLateRunsAsync();
        return new StopReason.FailedJob(Standing(run => run.Unfinished), [.. ci.StillGoing, .. codeQl.StillGoing]);

        async Task LookForLateRunsAsync()
        {
            try
            {
                await LookUntilAsync(new Deadline(clock, poll, LandingStop.LateRuns), () => !MayBeUnlisted);
            }
            catch (GitHubException)
            {
                await SayAsync("the failed job stops the landing all the same");
            }
        }

        Task<bool> LookUntilAsync(Deadline until, Func<bool> done)
            => until.PollAsync(
                async () =>
                {
                    await ci.LookAsync(ct);
                    await codeQl.LookAsync(ct);
                    if (ci.Found && codeQl.Found)
                        MayBeUnlisted = false;
                    return done() ? Polled.Ended(true) : Polled.Pending<bool>();
                },
                () => Task.FromResult(false),
                ct);

        string Standing(Func<FollowedRun, RunOutcome> without) => $"CI: {ci.Outcome ?? without(ci)}. CodeQL: {codeQl.Outcome ?? without(codeQl)}";
    }

    /// <summary>Whether the newest ready run of each workflow ended in success.</summary>
    /// <param name="stopBy">For a stop, when to give up on a GitHub that cannot be reached; a run that cannot be read has then not succeeded.</param>
    /// <param name="ct">A signal.</param>
    public async Task<bool> SucceededAsync(DateTimeOffset? stopBy, CancellationToken ct)
        => await new FollowedRun(this, AwaitedWorkflows.Ci, null).SucceededAsync(stopBy, ct)
            && await new FollowedRun(this, AwaitedWorkflows.CodeQl, null).SucceededAsync(stopBy, ct);

    private async Task<IReadOnlyList<WorkflowRunSummary>> ListAsync(string workflow, DateTimeOffset? stopBy, CancellationToken ct)
        => (await calls.TryAskAsync(token => gitHub.RunsAsync(workflow, sha, token), stopBy, ct)).Answer ?? [];

    private async Task<WorkflowRun?> RunAsync(long id, DateTimeOffset? stopBy, CancellationToken ct)
        => (await calls.TryAskAsync(token => gitHub.RunAsync(id, token), stopBy, ct)).Answer;

    private Task SayAsync(string message) => calls.SayAsync(message);

    /// <summary>The ready run of one workflow on the pushed head, and the newer one that replaces it when it is cancelled.</summary>
    /// <param name="runs">The runs of the pushed head.</param>
    /// <param name="awaited">The workflow, and the job that makes a run of it a ready one.</param>
    /// <param name="since">When the PR became ready.</param>
    private sealed class FollowedRun(ReadyRuns runs, (string Workflow, string RootJob) awaited, DateTimeOffset? since)
    {
        private const string noRun = "no-run";

        private readonly HashSet<long> skip = [];
        private readonly HashSet<string> reported = [];
        private long? id;
        private string? url;

        /// <summary>How it ended, or that it cannot succeed any more; <c>null</c> until then.</summary>
        public RunOutcome? Outcome { get; private set; }

        public bool Found => url is not null;

        /// <summary>The run, when it had not ended at the last look; otherwise none.</summary>
        public IReadOnlyList<UnfinishedRun> StillGoing { get; private set; } = [];

        public RunOutcome Unfinished => new("unfinished", url ?? noRun);

        public RunOutcome TimedOut => new("timed-out", id?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? noRun);

        /// <summary>
        /// Whether the newest ready run, whenever it was created, ended in success. One that lists no job yet may be a
        /// ready one, so it counts as not succeeded.
        /// </summary>
        /// <param name="stopBy">As <see cref="ReadyRuns.SucceededAsync"/> takes it.</param>
        /// <param name="ct">A signal.</param>
        public async Task<bool> SucceededAsync(DateTimeOffset? stopBy, CancellationToken ct)
            => await NewestAsync(null, run => run.Jobs.Count == 0 || IsReady(run), stopBy, ct) is { Run.Conclusion: "success" };

        /// <summary>Looks at the run once, unless its outcome is known, and says which of its jobs finished.</summary>
        /// <param name="ct">A signal.</param>
        public async Task LookAsync(CancellationToken ct)
        {
            while (Outcome is null && (id ??= (await NewestAsync(since, IsReady, null, ct))?.Id) is { } current)
            {
                var run = (await runs.RunAsync(current, null, ct))!;
                url = run.Url;
                StillGoing = run.Status == "completed" ? [] : [new UnfinishedRun(AwaitedWorkflows.ShortName(awaited.Workflow), current)];
                await ReportAsync(run);
                var failed = run.Jobs
                    .Where(job => job is { Status: "completed", Conclusion: "failure" } && AwaitedWorkflows.StopsTheLanding(job.Name))
                    .Select(job => job.Name)
                    .ToList();
                var detail = failed.Count > 0 ? $"{run.Url} ({string.Join(", ", failed)})" : run.Url;
                if (run.Status != "completed")
                {
                    if (failed.Count > 0)
                        Outcome = new RunOutcome("failed", detail);
                    return;
                }

                skip.Add(current);
                id = run.Conclusion == "cancelled" ? (await NewestAsync(run.CreatedAt, IsReady, null, ct))?.Id : null;
                if (id is null)
                    Outcome = new RunOutcome(run.Conclusion ?? "null", detail);
            }
        }

        private bool IsReady(WorkflowRun run) => run.Jobs.Any(job => job.Name == awaited.RootJob && job.Conclusion != "skipped");

        private async Task<(long Id, WorkflowRun Run)?> NewestAsync(
            DateTimeOffset? from, Func<WorkflowRun, bool> counts, DateTimeOffset? stopBy, CancellationToken ct)
        {
            var listed = await runs.ListAsync(awaited.Workflow, stopBy, ct);
            var candidates = listed
                .Where(run => from is null || run.CreatedAt >= from)
                .OrderByDescending(run => run.CreatedAt)
                .Select(run => run.DatabaseId)
                .Where(run => !skip.Contains(run) && !runs.draftRuns.Contains(run));
            foreach (var candidate in candidates)
            {
                var run = await runs.RunAsync(candidate, stopBy, ct);
                if (run is null)
                    return null;
                if (counts(run))
                    return (candidate, run);
            }

            return null;
        }

        private async Task ReportAsync(WorkflowRun run)
        {
            var finished = run.Jobs
                .Where(job => job.Status == "completed" && job.Conclusion != "skipped")
                .Select(job => $"{job.Name}: {job.Conclusion}");
            foreach (var job in finished.Where(reported.Add))
                await runs.SayAsync($"{AwaitedWorkflows.ShortName(awaited.Workflow)}: {job}");
        }
    }

    private sealed record RunOutcome(string Conclusion, string Detail)
    {
        public bool Succeeded => Conclusion == "success";

        public bool Failed => Conclusion is "failed" or "failure";

        public override string ToString() => $"{Conclusion} {Detail}";
    }
}
