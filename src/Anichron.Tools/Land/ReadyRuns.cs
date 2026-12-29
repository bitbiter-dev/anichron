namespace Anichron.Tools.Land;

/// <summary>Finds the CI and CodeQL runs of one pushed head, and follows the ready ones until they end.</summary>
/// <param name="gitHub">GitHub, through <c>gh</c>.</param>
/// <param name="calls">Asks it.</param>
/// <param name="deadline">How long to wait for them.</param>
/// <param name="sha">The pushed head.</param>
internal sealed class ReadyRuns(IGitHub gitHub, GitHubCalls calls, Deadline deadline, string sha)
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
                var runs = await ListAsync(workflow, ct);
                draftRuns.UnionWith(runs.Select(run => run.DatabaseId));
                return runs.Count > 0 ? Polled.Ended(true) : Polled.Pending<bool>();
            },
            async () =>
            {
                await SayAsync($"{workflow} never started on {sha}");
                return false;
            },
            ct);

    /// <summary>Waits for both ready runs, until both succeeded (<c>null</c>) or one cannot; then says how each stands.</summary>
    /// <param name="since">When the PR became ready; an older run is none of them. <c>null</c> when a push alone started them.</param>
    /// <param name="ct">A signal.</param>
    public Task<string?> AwaitReadyRunsAsync(DateTimeOffset? since, CancellationToken ct)
    {
        var ci = new FollowedRun(this, AwaitedWorkflows.Ci, since);
        var codeQl = new FollowedRun(this, AwaitedWorkflows.CodeQl, since);
        return deadline.PollAsync(
            async () =>
            {
                await ci.LookAsync(ct);
                await codeQl.LookAsync(ct);
                if (ci.Found && codeQl.Found)
                    MayBeUnlisted = false;
                if (ci.Outcome is { Succeeded: false } || codeQl.Outcome is { Succeeded: false })
                    return Polled.Ended<string?>(Standing(run => run.Unfinished));
                return ci.Outcome is null || codeQl.Outcome is null ? Polled.Pending<string?>() : Polled.Ended<string?>(null);
            },
            () => Task.FromResult<string?>(Standing(run => run.TimedOut)),
            ct);

        string Standing(Func<FollowedRun, RunOutcome> without) => $"CI: {ci.Outcome ?? without(ci)}. CodeQL: {codeQl.Outcome ?? without(codeQl)}";
    }

    private Task<IReadOnlyList<WorkflowRunSummary>> ListAsync(string workflow, CancellationToken ct)
        => calls.AskAsync(token => gitHub.RunsAsync(workflow, sha, token), ct);

    private Task<WorkflowRun> RunAsync(long id, CancellationToken ct) => calls.AskAsync(token => gitHub.RunAsync(id, token), ct);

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

        public RunOutcome Unfinished => new("unfinished", url ?? noRun);

        public RunOutcome TimedOut => new("timed-out", id?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? noRun);

        /// <summary>Looks at the run once, unless its outcome is known, and says which of its jobs finished.</summary>
        /// <param name="ct">A signal.</param>
        public async Task LookAsync(CancellationToken ct)
        {
            while (Outcome is null && (id ??= await NewestAsync(since, ct)) is { } current)
            {
                var run = await runs.RunAsync(current, ct);
                url = run.Url;
                await ReportAsync(run);
                if (run.Status != "completed")
                {
                    var failed = run.Jobs.Where(job => job is { Status: "completed", Conclusion: "failure" }).Select(job => job.Name).ToList();
                    if (failed.Exists(AwaitedWorkflows.StopsTheLanding))
                        Outcome = new RunOutcome("failed", $"{run.Url} ({string.Join(", ", failed)})");
                    return;
                }

                skip.Add(current);
                id = run.Conclusion == "cancelled" ? await NewestAsync(run.CreatedAt, ct) : null;
                if (id is null)
                    Outcome = new RunOutcome(run.Conclusion ?? "null", run.Url);
            }
        }

        private async Task<long?> NewestAsync(DateTimeOffset? from, CancellationToken ct)
        {
            var listed = await runs.ListAsync(awaited.Workflow, ct);
            var candidates = listed
                .Where(run => from is null || run.CreatedAt >= from)
                .OrderByDescending(run => run.CreatedAt)
                .Select(run => run.DatabaseId)
                .Where(run => !skip.Contains(run) && !runs.draftRuns.Contains(run));
            foreach (var candidate in candidates)
            {
                var run = await runs.RunAsync(candidate, ct);
                if (run.Jobs.Any(job => job.Name == awaited.RootJob && job.Conclusion != "skipped"))
                    return candidate;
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

        public override string ToString() => $"{Conclusion} {Detail}";
    }
}
