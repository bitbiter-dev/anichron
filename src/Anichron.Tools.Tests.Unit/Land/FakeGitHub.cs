using Anichron.Testing.Time;
using Anichron.Tools.Land;

namespace Anichron.Tools.Tests.Unit.Land;

/// <summary>
/// PR #7 of <see cref="FakeGit"/>'s branch, its CI and CodeQL runs and its required checks. Every call
/// honours cancellation, and a run that never ends fails at once instead of spinning.
/// </summary>
/// <param name="git">The worktree, whose pushed head is the PR's.</param>
/// <param name="timeline">Its clock is moved on by outages and refusals; a merge call that hangs records "merge hangs".</param>
/// <param name="events">Where each call is recorded.</param>
/// <param name="signal">Cancelled where a test sends a signal.</param>
internal sealed class FakeGitHub(FakeGit git, Timeline timeline, List<string> events, CancellationTokenSource signal)
    : IGitHub
{
    public const int Number = 7;

    private const int MaxCalls = 2000;
    private static readonly DateTimeOffset ReadyAt = At("2026-11-13T10:00:00Z");

    private int calls;
    private int bodyReads;
    private bool draftAgain;
    private bool draftRunsStarted;
    private readonly HashSet<string> listed = [];
    private readonly List<DateTimeOffset> readyEvents = [At("2026-11-12T09:00:00Z")];

    public bool Exists { get; set; } = true;

    public bool IsDraft { get; set; }

    public string State { get; set; } = "OPEN";

    public string Base { get; set; } = "master";

    /// <summary>The branch's other open PRs.</summary>
    public List<OpenPullRequest> Others { get; } = [];

    public string Body { get; set; } = DoneBody(Shas.Head0, "| pr-shape | DONE | done | title and body as shown |");

    public string? BodyLater { get; set; }

    public List<string> MergeStates { get; } = ["CLEAN"];

    public Action? OnBehind { get; set; }

    /// <summary>What <c>pr checks</c> reports on the head before landing views a run: none, unless it <see cref="Passed"/>.</summary>
    public List<RequiredCheck> HeadChecks { get; } = [];

    private readonly Dictionary<string, WorkflowRun> lastViewed = [];

    public bool NoReadyEvent { get; set; }

    public Dictionary<string, List<WorkflowRunSummary>> Runs { get; } = new()
    {
        ["ci.yml"] = [Summary(1, "2026-11-13T09:59:00Z"), Summary(2, "2026-11-13T10:00:05Z"), Summary(3, "2026-11-13T10:00:03Z")],
        ["codeql.yml"] = [Summary(4, "2026-11-13T10:00:04Z")],
    };

    public Dictionary<string, List<WorkflowRunSummary>> RunsLater { get; } = [];

    /// <summary>The runs a push to the draft PR starts on the pushed head, listed beside the ready ones.</summary>
    public Dictionary<string, List<WorkflowRunSummary>> DraftRuns { get; } = new()
    {
        ["ci.yml"] = [Summary(8, "2026-11-13T09:59:50Z")],
        ["codeql.yml"] = [Summary(9, "2026-11-13T09:59:51Z")],
    };

    /// <summary>How many lists of each workflow's draft runs are empty before GitHub shows them.</summary>
    public Dictionary<string, int> DraftRunsListedAfter { get; } = [];

    /// <summary>Called when the draft's runs are listed, before the PR is ready.</summary>
    public Action? OnDraftList { get; set; }

    public Dictionary<long, WorkflowRun> RunViews { get; } = new()
    {
        [1] = Run(1, "success", "Changes", "success", "2026-11-13T09:59:00Z"),
        [2] = Run(2, "failure", "Changes", "skipped", "2026-11-13T10:00:05Z"),
        [3] = Run(3, "success", "Changes", "success", "2026-11-13T10:00:03Z"),
        [4] = Run(4, "success", "Analyze (C#)", "success", "2026-11-13T10:00:04Z"),
        [8] = Run(8, "success", "Changes", "skipped", "2026-11-13T09:59:50Z"),
        [9] = Run(9, "skipped", "Analyze (C#)", "skipped", "2026-11-13T09:59:51Z"),
    };

    public Dictionary<long, int> Pending { get; } = [];

    public TimeSpan PendingStep { get; set; }

    public TimeSpan? JumpOnPending { get; set; }

    public List<RequiredCheck> Checks { get; } = [new("CI gate", "pass"), new("CodeQL", "skipping")];

    /// <summary>What <c>pr checks</c> reports while a run goes on: a neutral CodeQL, and no gate before its job starts.</summary>
    public IReadOnlyList<RequiredCheck> ChecksWhileRunning { get; set; } = [new("CodeQL", "skipping")];

    public bool NoChecksYet { get; set; }

    public int? RunListFailures { get; set; }

    /// <summary>The run GitHub refuses to show.</summary>
    public long? RefusedRunView { get; set; }

    public string FailureMessage { get; set; } = "error connecting to api.github.com";

    public TimeSpan FailureStep { get; set; }

    public bool SignalOnFailure { get; set; }

    /// <summary>The runs GitHub lists only from the given list call of a stop on, counted from 1.</summary>
    public (int From, string Workflow, WorkflowRunSummary Run)[] ListedLate { get; set; } = [];

    /// <summary>The list call of a stop that GitHub refuses, counted from 1.</summary>
    public int? RefusedStopList { get; set; }

    /// <summary>What <c>run cancel</c> fails with, and how often.</summary>
    public (string Message, int Times) CancelFails { get; set; }

    /// <summary>The heads each workflow's runs were listed on since the PR was made a draft again, in order.</summary>
    public List<string> StopLists { get; } = [];

    public bool ClosesOnView { get; set; }

    public bool SignalOnReady { get; set; }

    public bool AllFail { get; set; }

    public string AllFailMessage { get; set; } = "error connecting to api.github.com";

    public bool BreakAfterRunListFailure { get; set; }

    public int MergeHangsUnmerged { get; set; }

    public int MergeRefusals { get; set; }

    public int MergeOutages { get; set; }

    public bool MergeRefused { get; set; }

    public Action? OnMerge { get; set; }

    public TimeSpan MergeStep { get; set; }

    public bool MergeCloses { get; set; }

    public bool MergeHangs { get; set; }

    public bool SignalOnMerge { get; set; }

    public List<string?> RemoteAtReady { get; } = [];

    public static DateTimeOffset At(string time) => DateTimeOffset.Parse(time, System.Globalization.CultureInfo.InvariantCulture);

    public static string DoneBody(string reviewed, string rows)
        => $"Closes #9.\n\n## Summary\n\nWhat it does.\n\n## Done\n\nReviewed at {reviewed}.\n\n| Row | Verdict | Claim | Evidence |\n|---|---|---|---|\n{rows}\n\n## Notes\n\n| Row | Verdict | Claim | Evidence |\n|---|---|---|---|\n| x | MISSING | — | outside ## Done |\n";

    public static WorkflowRunSummary Summary(long id, string created) => new(id, "completed", At(created));

    public static WorkflowRun Run(long id, string conclusion, string job, string jobConclusion, string created)
        => new("completed", conclusion, $"https://ci/{id}", At(created), [new WorkflowJob(job, "completed", jobConclusion)]);

    /// <summary>Run <paramref name="id"/> goes on, its job <paramref name="rootJob"/> passed and <paramref name="jobs"/> ended so.</summary>
    /// <param name="id">The run.</param>
    /// <param name="rootJob">The job that makes it a ready run.</param>
    /// <param name="jobs">Its other finished jobs.</param>
    public void StillRunning(long id, string rootJob, params (string Name, string Conclusion)[] jobs)
    {
        Pending[id] = int.MaxValue;
        RunViews[id] = RunViews[id] with
        {
            Jobs = [new WorkflowJob(rootJob, "completed", "success"), .. jobs.Select(job => new WorkflowJob(job.Name, "completed", job.Conclusion))],
        };
    }

    /// <summary>A head whose required checks passed, its CodeQL one neutral, and <paramref name="extra"/>.</summary>
    /// <param name="extra">More required checks.</param>
    public void Passed(params RequiredCheck[] extra)
    {
        HeadChecks.Clear();
        HeadChecks.AddRange([new("CI gate", "pass"), new("CodeQL", "skipping"), .. extra]);
    }

    public async Task<IReadOnlyList<OpenPullRequest>> OpenPullRequestsAsync(string branch, CancellationToken ct)
    {
        await CallAsync("pr list", ct);
        events.Add("list");
        return Exists && State == "OPEN" ? [new OpenPullRequest(Number, IsDraft, Base), .. Others] : [];
    }

    public async Task<string> BodyAsync(int number, CancellationToken ct)
    {
        await CallAsync("pr view", ct);
        events.Add("body");
        return bodyReads++ > 0 && BodyLater is not null ? BodyLater : Body;
    }

    public async Task<string> TitleAsync(int number, CancellationToken ct)
    {
        await CallAsync("pr view", ct);
        events.Add("title");
        return "feat(x): A thing (#7)";
    }

    public async Task<PullRequestView> ViewAsync(int number, CancellationToken ct)
    {
        await CallAsync("pr view", ct);
        events.Add("view");
        if (ClosesOnView)
            State = "CLOSED";
        var state = MergeStates[0];
        if (MergeStates.Count > 1)
            MergeStates.RemoveAt(0);
        if (state == "BEHIND")
        {
            OnBehind?.Invoke();
            OnBehind = null;
        }

        return new PullRequestView(State, IsDraft, git.Remote ?? "", state);
    }

    public async Task MarkReadyAsync(int number, CancellationToken ct)
    {
        await CallAsync("pr ready", ct);
        events.Add("ready");
        RemoteAtReady.Add(git.Remote);
        if (!NoReadyEvent)
            readyEvents.Add(ReadyAt);
        IsDraft = draftAgain = false;
        if (SignalOnReady)
            await signal.CancelAsync();
    }

    public async Task MarkDraftAsync(int number, CancellationToken ct)
    {
        await CallAsync("pr ready", ct);
        events.Add("draft");
        IsDraft = draftAgain = true;
    }

    public async Task<IReadOnlyList<DateTimeOffset>> ReadyEventsAsync(int number, CancellationToken ct)
    {
        await CallAsync("api --paginate", ct);
        return [.. readyEvents];
    }

    public async Task<IReadOnlyList<WorkflowRunSummary>> RunsAsync(string workflow, string sha, CancellationToken ct)
    {
        await CallAsync("run list", ct);
        if (RunListFailures > 0)
            FailRunList();
        events.Add($"runs {workflow} {sha}");
        if (draftAgain)
            return ListForAStop(workflow, sha);
        if (IsDraft)
            return ListForADraft(workflow);
        var first = listed.Add(workflow);
        var runs = !first && RunsLater.TryGetValue(workflow, out var later) ? later : Runs[workflow];
        return [.. PushedDraftRuns(workflow).Concat(runs).Select(Listed)];
    }

    private List<WorkflowRunSummary> PushedDraftRuns(string workflow) => draftRunsStarted ? DraftRuns[workflow] : [];

    private WorkflowRunSummary[] ListForADraft(string workflow)
    {
        draftRunsStarted = true;
        OnDraftList?.Invoke();
        if (DraftRunsListedAfter.GetValueOrDefault(workflow) > 0)
        {
            DraftRunsListedAfter[workflow]--;
            return [];
        }

        return [.. DraftRuns[workflow].Select(Listed)];
    }

    private WorkflowRunSummary[] ListForAStop(string workflow, string sha)
    {
        StopLists.Add($"{workflow} {sha}");
        timeline.Clock.Advance(TimeSpan.FromSeconds(10));
        if (StopLists.Count == RefusedStopList)
            throw new GitHubException("run list", "HTTP 403: Forbidden", false);
        return [.. PushedDraftRuns(workflow)
            .Concat(Runs[workflow])
            .Concat(ListedLate.Where(late => late.Workflow == workflow && StopLists.Count >= late.From).Select(late => late.Run))
            .Select(Listed)];
    }

    private WorkflowRunSummary Listed(WorkflowRunSummary run)
        => run with { Status = Pending.GetValueOrDefault(run.DatabaseId) > 0 ? "in_progress" : run.Status };

    public async Task<WorkflowRun> RunAsync(long id, CancellationToken ct)
    {
        await CallAsync("run view", ct);
        events.Add($"run {id}");
        if (id == RefusedRunView)
            throw new GitHubException("run view", "HTTP 403: Forbidden", false);
        var run = ViewRun(id);
        lastViewed[Runs.Concat(RunsLater).Concat(DraftRuns).First(runs => runs.Value.Exists(summary => summary.DatabaseId == id)).Key] = run;
        return run;
    }

    private WorkflowRun ViewRun(long id)
    {
        if (Pending.GetValueOrDefault(id) > 0)
        {
            Pending[id]--;
            if (JumpOnPending is { } jump)
                timeline.Clock.Advance(jump);
            JumpOnPending = null;
            timeline.Clock.Advance(PendingStep);
            return RunViews[id] with { Status = "in_progress", Conclusion = null };
        }

        return RunViews[id];
    }

    public async Task CancelRunAsync(long id, CancellationToken ct)
    {
        await CallAsync("run cancel", ct);
        events.Add($"cancel {id}");
        if (CancelFails.Times > 0)
        {
            timeline.Clock.Advance(FailureStep);
            CancelFails = CancelFails with { Times = CancelFails.Times - 1 };
            throw new GitHubException("run cancel", CancelFails.Message, GhCli.IsUnreachable(CancelFails.Message));
        }
    }

    public async Task<IReadOnlyList<RequiredCheck>> RequiredChecksAsync(int number, CancellationToken ct)
    {
        await CallAsync("pr checks", ct);
        events.Add("checks");
        return RequiredChecks.Of(["CI gate", "CodeQL"], ReportedChecks());
    }

    private IReadOnlyList<RequiredCheck> ReportedChecks()
    {
        if (lastViewed.Count == 0)
            return [.. HeadChecks];
        if (lastViewed.Values.Any(run => run.Conclusion is null))
            return ChecksWhileRunning;
        if (lastViewed.GetValueOrDefault("ci.yml") is { Conclusion: not "success" })
            return [new("CI gate", "fail"), new("CodeQL", "skipping")];
        if (NoChecksYet)
        {
            NoChecksYet = false;
            return [];
        }

        return [.. Checks];
    }

    public async Task MergeAsync(int number, string sha, CancellationToken ct)
    {
        await CallAsync("pr merge", ct);
        events.Add($"merge {sha}");
        OnMerge?.Invoke();
        if (MergeCloses)
        {
            State = "CLOSED";
            throw new GitHubException("pr merge", "the PR was closed", false);
        }

        if (MergeHangsUnmerged > 0)
        {
            MergeHangsUnmerged--;
            timeline.Record("merge hangs");
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        }

        if (MergeHangs)
        {
            State = "MERGED";
            timeline.Record("merge hangs");
            if (SignalOnMerge)
                await signal.CancelAsync();
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        }

        if (MergeRefused)
        {
            timeline.Clock.Advance(MergeStep);
            throw new GitHubException("pr merge", "merge refused", false);
        }

        if (MergeStates[0] == "BEHIND" && MergeOutages == 0)
            throw new GitHubException("pr merge", "the head branch is not up to date with the base branch", false);

        if (MergeOutages > 0)
        {
            MergeOutages--;
            timeline.Clock.Advance(MergeStep);
            throw new GitHubException("pr merge", "GraphQL: Something went wrong while executing your query", true);
        }

        if (MergeRefusals > 0)
        {
            MergeRefusals--;
            throw new GitHubException("pr merge", "merge refused", false);
        }

        State = "MERGED";
    }

    private async Task CallAsync(string command, CancellationToken ct)
    {
        await Task.Yield();
        ct.ThrowIfCancellationRequested();
        if (++calls > MaxCalls)
            throw new InvalidOperationException($"more than {MaxCalls} GitHub calls: the run never ends");
        if (AllFail)
        {
            timeline.Clock.Advance(TimeSpan.FromSeconds(300));
            throw new GitHubException(command, AllFailMessage, GhCli.IsUnreachable(AllFailMessage));
        }
    }

    private void FailRunList()
    {
        RunListFailures--;
        timeline.Clock.Advance(FailureStep);
        if (SignalOnFailure)
        {
            SignalOnFailure = false;
            AllFail = true;
            signal.Cancel();
        }

        if (BreakAfterRunListFailure)
        {
            AllFail = true;
            AllFailMessage = FailureMessage;
        }

        throw new GitHubException("run list", FailureMessage, GhCli.IsUnreachable(FailureMessage));
    }
}
