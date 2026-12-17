using Anichron.Tools.Land;
using Microsoft.Extensions.Time.Testing;

namespace Anichron.Tools.Tests.Unit.Land;

/// <summary>
/// PR #7 of <see cref="FakeGit"/>'s branch, its CI and CodeQL runs and its required checks. Every call
/// honours cancellation, and a run that never ends fails at once instead of spinning.
/// </summary>
/// <param name="git">The worktree, whose pushed head is the PR's.</param>
/// <param name="clock">Moved on by outages and refusals.</param>
/// <param name="events">Where each call is recorded.</param>
/// <param name="signal">Cancelled where a test sends a signal.</param>
internal sealed class FakeGitHub(FakeGit git, FakeTimeProvider clock, List<string> events, CancellationTokenSource signal)
    : IGitHub
{
    public const int Number = 7;

    private const int MaxCalls = 2000;
    private static readonly DateTimeOffset ReadyAt = At("2026-11-13T10:00:00Z");

    private int calls;
    private int bodyReads;
    private readonly HashSet<string> listed = [];
    private readonly List<DateTimeOffset> readyEvents = [At("2026-11-12T09:00:00Z")];

    public bool Exists { get; set; } = true;

    public bool IsDraft { get; set; }

    public string State { get; set; } = "OPEN";

    public string Body { get; set; } = DoneBody(Shas.Head0, "| pr-shape | DONE | done | title and body as shown |");

    public string? BodyLater { get; set; }

    public List<string> MergeStates { get; } = ["CLEAN"];

    public Action? OnBehind { get; set; }

    public List<CheckRun> Rollup { get; } = [];

    public bool NoReadyEvent { get; set; }

    public Dictionary<string, List<WorkflowRunSummary>> Runs { get; } = new()
    {
        ["ci.yml"] = [Summary(1, "2026-11-13T09:59:00Z"), Summary(2, "2026-11-13T10:00:05Z"), Summary(3, "2026-11-13T10:00:03Z")],
        ["codeql.yml"] = [Summary(4, "2026-11-13T10:00:04Z")],
    };

    public Dictionary<string, List<WorkflowRunSummary>> RunsLater { get; } = [];

    public HashSet<string> NoRunsOn { get; } = [];

    public Dictionary<long, WorkflowRun> RunViews { get; } = new()
    {
        [1] = Run(1, "success", "Changes", "success", "2026-11-13T09:59:00Z"),
        [2] = Run(2, "failure", "Changes", "skipped", "2026-11-13T10:00:05Z"),
        [3] = Run(3, "success", "Changes", "success", "2026-11-13T10:00:03Z"),
        [4] = Run(4, "success", "Analyze (C#)", "success", "2026-11-13T10:00:04Z"),
    };

    public Dictionary<long, int> Pending { get; } = [];

    public TimeSpan PendingStep { get; set; }

    public TimeSpan? JumpOnPending { get; set; }

    public List<RequiredCheck> Checks { get; } = [new("CI gate", "pass"), new("CodeQL", "pass")];

    public bool NoChecksYet { get; set; }

    public int? RunListFailures { get; set; }

    public string FailureMessage { get; set; } = "error connecting to api.github.com";

    public TimeSpan FailureStep { get; set; }

    public bool SignalOnFailure { get; set; }

    public bool AllFail { get; set; }

    public string AllFailMessage { get; set; } = "error connecting to api.github.com";

    public bool BreakAfterRunListFailure { get; set; }

    public bool MergeHangsUnmerged { get; set; }

    public int MergeRefusals { get; set; }

    public bool MergeRefused { get; set; }

    public TimeSpan RefusalStep { get; set; }

    public bool MergeCloses { get; set; }

    public bool MergeHangs { get; set; }

    public bool SignalOnMerge { get; set; }

    public List<string?> RemoteAtReady { get; } = [];

    public static DateTimeOffset At(string time) => DateTimeOffset.Parse(time, System.Globalization.CultureInfo.InvariantCulture);

    public static string DoneBody(string reviewed, string rows)
        => $"Closes #9.\n\n## Summary\n\nWhat it does.\n\n## Done\n\nReviewed at {reviewed}.\n\n| Row | Verdict | Claim | Evidence |\n|---|---|---|---|\n{rows}\n\n## Notes\n\n| Row | Verdict | Claim | Evidence |\n|---|---|---|---|\n| x | MISSING | — | outside ## Done |\n";

    public static WorkflowRunSummary Summary(long id, string created) => new(id, At(created));

    public static WorkflowRun Run(long id, string conclusion, string job, string jobConclusion, string created)
        => new("completed", conclusion, $"https://ci/{id}", At(created), [new WorkflowJob(job, "completed", jobConclusion)]);

    public static CheckRun Check(string name, string status, string conclusion, string completed)
        => new(name, status, conclusion, completed.Length == 0 ? null : At(completed));

    /// <summary>A head where CI gate and CodeQL passed, and <paramref name="extra"/>.</summary>
    /// <param name="extra">More checks in the rollup.</param>
    public void Passed(params CheckRun[] extra)
    {
        Rollup.Clear();
        Rollup.Add(Check("CI gate", "COMPLETED", "SUCCESS", "2026-11-13T10:40:00Z"));
        Rollup.Add(Check("CodeQL", "COMPLETED", "NEUTRAL", "2026-11-13T10:05:00Z"));
        Rollup.AddRange(extra);
    }

    public Task<IReadOnlyList<OpenPullRequest>> OpenPullRequestsAsync(string branch, CancellationToken ct)
    {
        Call("pr list", ct);
        events.Add("list");
        IReadOnlyList<OpenPullRequest> open = Exists && State == "OPEN" ? [new OpenPullRequest(Number, IsDraft)] : [];
        return Task.FromResult(open);
    }

    public Task<string> BodyAsync(int number, CancellationToken ct)
    {
        Call("pr view", ct);
        events.Add("body");
        return Task.FromResult(bodyReads++ > 0 && BodyLater is not null ? BodyLater : Body);
    }

    public Task<PullRequestView> ViewAsync(int number, CancellationToken ct)
    {
        Call("pr view", ct);
        events.Add("view");
        var state = MergeStates[0];
        if (MergeStates.Count > 1)
            MergeStates.RemoveAt(0);
        if (state == "BEHIND")
        {
            OnBehind?.Invoke();
            OnBehind = null;
        }

        return Task.FromResult(new PullRequestView(State, IsDraft, git.Remote ?? "", state, [.. Rollup]));
    }

    public Task MarkReadyAsync(int number, CancellationToken ct)
    {
        Call("pr ready", ct);
        events.Add("ready");
        RemoteAtReady.Add(git.Remote);
        if (!NoReadyEvent)
            readyEvents.Add(ReadyAt);
        IsDraft = false;
        return Task.CompletedTask;
    }

    public Task MarkDraftAsync(int number, CancellationToken ct)
    {
        Call("pr ready", ct);
        events.Add("draft");
        IsDraft = true;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<DateTimeOffset>> ReadyEventsAsync(int number, CancellationToken ct)
    {
        Call("api --paginate", ct);
        return Task.FromResult<IReadOnlyList<DateTimeOffset>>([.. readyEvents]);
    }

    public Task<IReadOnlyList<WorkflowRunSummary>> RunsAsync(string workflow, string sha, CancellationToken ct)
    {
        Call("run list", ct);
        if (RunListFailures > 0)
            FailRunList();
        events.Add($"runs {workflow} {sha}");
        if (NoRunsOn.Contains(sha))
            return Task.FromResult<IReadOnlyList<WorkflowRunSummary>>([]);
        var first = listed.Add(workflow);
        var runs = !first && RunsLater.TryGetValue(workflow, out var later) ? later : Runs[workflow];
        return Task.FromResult<IReadOnlyList<WorkflowRunSummary>>([.. runs]);
    }

    public Task<WorkflowRun> RunAsync(long id, CancellationToken ct)
    {
        Call("run view", ct);
        events.Add($"run {id}");
        if (Pending.GetValueOrDefault(id) > 0)
        {
            Pending[id]--;
            if (JumpOnPending is { } jump)
                clock.Advance(jump);
            JumpOnPending = null;
            clock.Advance(PendingStep);
            return Task.FromResult(RunViews[id] with { Status = "in_progress", Conclusion = null });
        }

        return Task.FromResult(RunViews[id]);
    }

    public Task<IReadOnlyList<RequiredCheck>> RequiredChecksAsync(int number, CancellationToken ct)
    {
        Call("pr checks", ct);
        events.Add("checks");
        if (NoChecksYet)
        {
            NoChecksYet = false;
            return Task.FromResult<IReadOnlyList<RequiredCheck>>([]);
        }

        return Task.FromResult<IReadOnlyList<RequiredCheck>>([.. Checks]);
    }

    public async Task MergeAsync(int number, string sha, CancellationToken ct)
    {
        Call("pr merge", ct);
        events.Add($"merge {sha}");
        if (MergeCloses)
        {
            State = "CLOSED";
            throw new GitHubException("pr merge", "the PR was closed", false);
        }

        if (MergeHangsUnmerged)
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);

        if (MergeHangs)
        {
            State = "MERGED";
            if (SignalOnMerge)
                await signal.CancelAsync();
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        }

        if (MergeRefused)
        {
            clock.Advance(RefusalStep);
            throw new GitHubException("pr merge", "merge refused", false);
        }

        if (MergeRefusals > 0)
        {
            MergeRefusals--;
            throw new GitHubException("pr merge", "merge refused", false);
        }

        State = "MERGED";
    }

    private void Call(string command, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (++calls > MaxCalls)
            throw new InvalidOperationException($"more than {MaxCalls} GitHub calls: the run never ends");
        if (AllFail)
        {
            clock.Advance(TimeSpan.FromSeconds(300));
            throw new GitHubException(command, AllFailMessage, GhCli.IsUnreachable(AllFailMessage));
        }
    }

    private void FailRunList()
    {
        RunListFailures--;
        clock.Advance(FailureStep);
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
