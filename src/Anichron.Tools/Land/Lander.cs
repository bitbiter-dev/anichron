using Anichron.Tools.Done;

namespace Anichron.Tools.Land;

/// <summary>Lands a branch on master for <c>scripts/land.sh</c>, whose header gives the exit codes.</summary>
/// <remarks>
/// <list type="number">
/// <item>Merges origin/master. A conflict aborts the merge and stops, so the agent resolves it outside the lock, has
/// it reviewed again and lands again; a merge on the branch that changes a file only its other side changed, or neither
/// did, stops it (<c>scripts/merge-review.sh</c>).</item>
/// <item>Checks the PR's <c>## Done</c> (<see cref="DoneBlock"/>): every verdict DONE, at a reviewed sha that is an
/// ancestor of HEAD followed only by merges that match git's own. Then marks the branch's open PR ready, waits for the
/// runs that starts on the old head, and pushes (with no open PR it stops; with nothing to push, or an old head that
/// conflicts with master, it pushes first and then marks the PR ready).</item>
/// <item>Waits for both runs and every required check, reads <c>## Done</c> again, and squash-merges. A ready PR with
/// nothing to merge in or push whose head already passed every required check is merged without a new run. When
/// master moved while CI ran, it goes back to 1.</item>
/// <item>Removes the worktree and the local branch.</item>
/// </list>
/// <para>
/// Every <c>gh</c> call that cannot reach GitHub is tried again every poll (<see cref="RetryAsync"/>): until it
/// answers, the merge call within <see cref="LandSettings.MergeWindow"/> (a refusal while the PR is BLOCKED or UNKNOWN
/// too), and the calls that put the PR back within <see cref="StopBudget"/>. A wait for CI or the required checks ends
/// at <see cref="LandSettings.Timeout"/>, not counting time asleep or with <c>gh</c> failing (<see cref="Slack"/>).
/// Anything else stops it and puts the PR back to draft, except when every required check passed at its head (it stays
/// ready) or <c>## Done</c> was refused on the first round (it stays as it was).
/// </para>
/// </remarks>
/// <param name="gitHub">GitHub, through <c>gh</c>.</param>
/// <param name="git">The worktree being landed.</param>
/// <param name="clock">Every clock read and wait.</param>
/// <param name="enterDirectory">Moves the process out of the worktree before removing it.</param>
/// <param name="settings">The waits.</param>
/// <param name="branch">The worktree's branch.</param>
/// <param name="say">Where its own lines go.</param>
/// <param name="log">Where what <c>gh</c> printed goes.</param>
internal sealed class Lander(
    IGitHub gitHub, IGit git, TimeProvider clock, Action<string> enterDirectory, LandSettings settings, string branch, TextWriter say, TextWriter log)
{

    private const string definitionOfDone = "(.claude/docs/definition-of-done.md)";
    private const string signalled = "land.sh was stopped by a signal.";

    /// <summary>The CI workflow, and the job whose run, not skipped, makes a run of it a ready one.</summary>
    internal static (string Workflow, string RootJob) Ci => ("ci.yml", "Changes");

    /// <summary>The CodeQL workflow, and the job whose run, not skipped, makes a run of it a ready one.</summary>
    internal static (string Workflow, string RootJob) CodeQl => ("codeql.yml", "Analyze (C#)");

    private int number;
    private string sha = null!;
    private bool draft;
    private bool armed;
    private DateTimeOffset? since;
    private DateTimeOffset last;
    private DateTimeOffset deadline;

    private static TimeSpan Slack => TimeSpan.FromSeconds(120);

    private static TimeSpan StopBudget => TimeSpan.FromSeconds(600);

    private TimeSpan Poll => TimeSpan.FromSeconds(settings.Poll);

    /// <summary>Lands the branch, and returns 0 once it is merged and cleaned up.</summary>
    /// <param name="ct">A signal: puts the PR back to draft once its <c>## Done</c> has been accepted.</param>
    /// <exception cref="ToolStopException">Not landed, or not cleaned up, with the exit code.</exception>
    public async Task<int> LandAsync(CancellationToken ct)
    {
        try
        {
            await MergeAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested && armed)
        {
            throw await BackToDraftAsync(signalled);
        }
        catch (GitException e)
        {
            throw await StopAsync(e.Message);
        }

        await SayAsync($"merged PR #{number}");
        return await CleanUpAsync();
    }

    private Task SayAsync(string message) => say.WriteLineAsync(message);

    private Task ShowAsync(string text) => log.WriteLineAsync(text);

    private async Task MergeAsync(CancellationToken ct)
    {
        var again = false;
        while (true)
        {
            var headBeforeMerge = await git.HeadAsync(ct);
            if (!await git.FetchMasterAsync(ct))
                throw await StopAsync("cannot fetch origin/master");
            if (!await git.MergeMasterAsync(ct))
            {
                throw await StopAsync(
                    "merging origin/master failed (see above). Merge it yourself and resolve the conflict, run the tests you touched, run scripts/merge-review.sh and check every hunk it prints against both sides, commit, push, run the dod-reviewer again, and run land.sh again");
            }

            await SayAsync($"merged origin/master into {branch}");
            if (!await git.MergesReviewedAsync(ct))
                throw await StopAsync("a merge on this branch changes files its sides did not (above): restore them, commit, and run land.sh again");

            last = clock.GetUtcNow();
            deadline = last + TimeSpan.FromSeconds(settings.Timeout);
            sha = await git.HeadAsync(ct);
            var remote = await RemoteHeadAsync(ct);
            var open = await AskAsync(token => gitHub.OpenPullRequestsAsync(branch, token), ct);
            if (open.Count == 0)
                throw new ToolStopException($"{branch} has no open PR: open the draft PR with ## Done first {definitionOfDone}");
            number = open[0].Number;
            draft = open[0].IsDraft;
            since = null;

            var refusal = await DoneRefusalAsync(ct);
            if (refusal is not null)
            {
                throw again
                    ? await BackToDraftAsync($"{refusal} {definitionOfDone}")
                    : new ToolStopException($"not landing PR #{number}: {refusal} {definitionOfDone}");
            }

            armed = true;
            await AwaitChecksAsync(headBeforeMerge, remote, ct);

            var state = (await AskAsync(token => gitHub.ViewAsync(number, token), ct)).MergeStateStatus;
            if (state != "BEHIND")
            {
                refusal = await DoneRefusalAsync(ct);
                if (refusal is not null)
                    throw await BackToDraftAsync($"{refusal} {definitionOfDone}");
                var ended = await MergePullRequestAsync(ct);
                if (ended.Ending == MergeEnding.Done)
                    return;
                if (ended.Ending == MergeEnding.Stopped)
                    throw await BackToDraftAsync(ended.Reason!);
            }

            again = true;
            await SayAsync("master moved while CI ran; merging it in and running CI again");
        }
    }

    private async Task<string?> RemoteHeadAsync(CancellationToken ct)
    {
        try
        {
            return await git.RemoteHeadAsync(branch, ct);
        }
        catch (GitException e)
        {
            await ShowAsync(e.Message);
            throw await StopAsync($"cannot read origin's {branch}");
        }
    }

    private async Task AwaitChecksAsync(string headBeforeMerge, string? remote, CancellationToken ct)
    {
        if (headBeforeMerge == sha
            && RequiredChecks.Passed(
                await AskAsync(token => gitHub.ViewAsync(number, token), ct),
                await AskAsync(token => gitHub.RequiredChecksAsync(number, token), ct),
                sha))
        {
            await SayAsync($"PR #{number} already passed CI at {sha}; merging");
            return;
        }

        if (remote == sha)
        {
            await MakeReadyAsync(ct);
        }
        else
        {
            if (draft && remote is not null && await git.MergesCleanlyAsync(remote, ct))
            {
                await MakeReadyAsync(ct);
                if (!await AwaitStartedAsync(Ci.Workflow, remote, ct) || !await AwaitStartedAsync(CodeQl.Workflow, remote, ct))
                    throw await BackToDraftAsync("Its ready runs on the old head never started.");
                since = null;
                draft = false;
            }

            if (!await git.PushAsync(branch, ct))
                throw await BackToDraftAsync($"Pushing {branch} failed.");
            await SayAsync($"pushed {branch}");
            if (draft)
                await MakeReadyAsync(ct);
        }

        await SayAsync($"PR #{number} is ready at {sha}; waiting for CI and CodeQL");
        var ci = await AwaitRunAsync(Ci, ct);
        var codeQl = await AwaitRunAsync(CodeQl, ct);
        if (!ci.Succeeded || !codeQl.Succeeded)
            throw await BackToDraftAsync($"CI: {ci}. CodeQL: {codeQl}");

        var failing = await AwaitRequiredAsync(ct);
        if (failing is not null)
            throw await BackToDraftAsync($"Required checks: {failing}");
        await SayAsync("every required check passed");
    }

    private async Task<string?> DoneRefusalAsync(CancellationToken ct)
    {
        var done = DoneBlock.Read(await AskAsync(token => gitHub.BodyAsync(number, token), ct));
        if (DoneBlock.Refusal(done) is { } refusal)
            return refusal;

        var reviewed = done!.Reviewed!;
        if (!await git.IsAncestorOfHeadAsync(reviewed, ct))
            return $"the reviewed commit {reviewed} is not an ancestor of HEAD";

        var after = await git.CommitsAfterAsync(reviewed, ct);
        if (after.Count > 0)
            return $"commits other than merges follow the reviewed one: {string.Join("; ", after.Select(commit => $"{commit.Short} {commit.Subject}"))}; run the dod-reviewer again";

        IReadOnlyList<string> resolved;
        try
        {
            resolved = [.. (await git.ResolvedMergesAsync(reviewed, ct)).Select(merge => merge.Short)];
        }
        catch (GitException)
        {
            return "scripts/merge-review.sh --resolved failed (above), so the merges after the reviewed commit are unchecked";
        }

        return resolved.Count > 0
            ? $"merges after the reviewed commit differ from git's own (scripts/merge-review.sh prints them): {string.Join(", ", resolved)}; run the dod-reviewer again"
            : null;
    }

    private async Task MakeReadyAsync(CancellationToken ct)
    {
        var seen = (await AskAsync(token => gitHub.ReadyEventsAsync(number, token), ct)).Count;
        if (!draft)
            await AskAsync(token => AnsweredAsync(() => gitHub.MarkDraftAsync(number, token)), ct);
        await AskAsync(token => AnsweredAsync(() => gitHub.MarkReadyAsync(number, token)), ct);
        since = await ReadySinceAsync(seen, ct) ?? throw await BackToDraftAsync("Its ready event could not be read.");
    }

    private Task<DateTimeOffset?> ReadySinceAsync(int seen, CancellationToken ct)
        => PollAsync(
            async () =>
            {
                var events = await AskAsync(token => gitHub.ReadyEventsAsync(number, token), ct);
                return events.Count > seen ? Polled.Ended<DateTimeOffset?>(events[^1]) : Polled.Pending<DateTimeOffset?>();
            },
            async () =>
            {
                await SayAsync("its ready_for_review event never appeared");
                return null;
            },
            ct);

    private Task<bool> AwaitStartedAsync(string workflow, string head, CancellationToken ct)
        => PollAsync(
            async () =>
            {
                var runs = await AskAsync(token => gitHub.RunsAsync(workflow, head, token), ct);
                return runs.Any(run => Since(run.CreatedAt)) ? Polled.Ended(true) : Polled.Pending<bool>();
            },
            async () =>
            {
                await SayAsync($"{workflow} never started on {head}");
                return false;
            },
            ct);

    private Task<RunOutcome> AwaitRunAsync((string Workflow, string RootJob) awaited, CancellationToken ct)
    {
        var (workflow, rootJob) = awaited;
        long? id = null;
        var skip = new HashSet<long>();
        var reported = new HashSet<string>();
        var name = Path.GetFileNameWithoutExtension(workflow);
        return PollAsync(
            async () =>
            {
                while ((id ??= await ReadyRunAsync(workflow, since, rootJob, skip, ct)) is { } current)
                {
                    var run = await AskAsync(token => gitHub.RunAsync(current, token), ct);
                    var finished = run.Jobs
                        .Where(job => job.Status == "completed" && job.Conclusion != "skipped")
                        .Select(job => $"{job.Name}: {job.Conclusion}");
                    foreach (var job in finished.Where(reported.Add))
                        await SayAsync($"{name}: {job}");

                    if (run.Status != "completed")
                        break;
                    skip.Add(current);
                    id = run.Conclusion == "cancelled" ? await ReadyRunAsync(workflow, run.CreatedAt, rootJob, skip, ct) : null;
                    if (id is null)
                        return Polled.Ended(new RunOutcome(run.Conclusion ?? "null", run.Url));
                }

                return Polled.Pending<RunOutcome>();
            },
            () => Task.FromResult(new RunOutcome("timed-out", id?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "no-run")),
            ct);
    }

    private async Task<long?> ReadyRunAsync(
        string workflow, DateTimeOffset? from, string rootJob, HashSet<long> skip, CancellationToken ct)
    {
        var runs = await AskAsync(token => gitHub.RunsAsync(workflow, sha, token), ct);
        var candidates = runs
            .Where(run => from is null || run.CreatedAt >= from)
            .OrderByDescending(run => run.CreatedAt)
            .Select(run => run.DatabaseId)
            .Where(id => !skip.Contains(id));
        foreach (var id in candidates)
        {
            var run = await AskAsync(token => gitHub.RunAsync(id, token), ct);
            if (run.Jobs.Any(job => job.Name == rootJob && job.Conclusion != "skipped"))
                return id;
        }

        return null;
    }

    private Task<string?> AwaitRequiredAsync(CancellationToken ct)
        => PollAsync(
            async () =>
            {
                var checks = await AskAsync(token => gitHub.RequiredChecksAsync(number, token), ct);
                if (!RequiredChecks.Settled(checks))
                    return Polled.Pending<string?>();
                var failing = RequiredChecks.Failing(checks);
                return Polled.Ended(failing.Count > 0 ? string.Join("; ", failing) : null);
            },
            () => Task.FromResult<string?>("required checks still pending at the timeout"),
            ct);

    private Task<MergeEnd> MergePullRequestAsync(CancellationToken ct)
        => RetryAsync(
            async token =>
            {
                var call = await MergeOnceAsync(token);
                return MergeTry(call, call == MergeCall.Merged ? null : await AskAsync(viewToken => gitHub.ViewAsync(number, viewToken), token));
            },
            clock.GetUtcNow() + TimeSpan.FromSeconds(settings.MergeWindow),
            ct);

    /// <summary>How one merge try ends, and why it is tried again; giving up ends as the try did.</summary>
    /// <param name="call">How the merge call ended.</param>
    /// <param name="view">The PR after a merge call that did not merge.</param>
    private Retried<MergeEnd> MergeTry(MergeCall call, PullRequestView? view)
    {
        const string unreachable = "gh pr merge could not reach GitHub";
        var refused = $"GitHub refused the merge (merge state {view?.MergeStateStatus}, gh's reason above).";
        return (call, view) switch
        {
            (MergeCall.Merged, _) or (_, { State: "MERGED" }) => new(MergeEnd.Done, null),
            (MergeCall.Unreachable, { MergeStateStatus: "BEHIND" }) => new(MergeEnd.Behind, unreachable),
            (MergeCall.Unreachable, _) => new(MergeEnd.Stopped($"{unreachable} within {settings.MergeWindow}s (gh's reason above)."), unreachable),
            (_, { MergeStateStatus: "BEHIND" }) => new(MergeEnd.Behind, null),
            (_, { MergeStateStatus: "BLOCKED" or "UNKNOWN" }) => new(MergeEnd.Stopped(refused), $"GitHub refused the merge of a {view.MergeStateStatus} PR"),
            _ => new(MergeEnd.Stopped(refused), null),
        };
    }

    private async Task<MergeCall> MergeOnceAsync(CancellationToken ct)
    {
        using var call = new CancellationTokenSource(TimeSpan.FromSeconds(settings.MergeCall), clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, call.Token);
        try
        {
            await gitHub.MergeAsync(number, sha, either.Token);
            return MergeCall.Merged;
        }
        catch (GitHubException e)
        {
            await ShowAsync(e.Error);
            return e.Unreachable ? MergeCall.Unreachable : MergeCall.Refused;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            await SayAsync($"gh pr merge did not return within {settings.MergeCall}s");
            return MergeCall.Unreachable;
        }
    }

    private async Task<int> CleanUpAsync()
    {
        string top;
        try
        {
            top = await git.TopLevelAsync(CancellationToken.None);
        }
        catch (GitException)
        {
            throw new ToolStopException($"merged PR #{number}, but cannot find the worktree to remove", 3, outlastsSignal: true);
        }

        string main;
        try
        {
            main = await git.MainCheckoutAsync(CancellationToken.None);
        }
        catch (GitException)
        {
            throw new ToolStopException($"merged PR #{number}, but cannot reach the main checkout to clean up", 3, outlastsSignal: true);
        }

        if (top != main)
        {
            enterDirectory(main);
            if (!await git.RemoveWorktreeAsync(main, top, CancellationToken.None))
                throw new ToolStopException($"merged PR #{number}, but removing {top} failed", 3, outlastsSignal: true);
            if (!await git.DeleteBranchAsync(main, branch, CancellationToken.None))
                throw new ToolStopException($"merged PR #{number}, but deleting branch {branch} failed", 3, outlastsSignal: true);
        }

        if (!await git.PruneAsync(main, CancellationToken.None))
            throw new ToolStopException($"merged PR #{number} and removed {top}, but git fetch --prune failed", 3, outlastsSignal: true);
        await SayAsync($"removed {top} and branch {branch}");
        return 0;
    }

    private async Task<ToolStopException> StopAsync(string reason)
        => number == 0 ? new ToolStopException(reason) : await BackToDraftAsync(reason);

    private async Task<ToolStopException> BackToDraftAsync(string reason)
    {
        var stopBy = clock.GetUtcNow() + StopBudget;
        var (_, view) = await TryAskAsync(token => gitHub.ViewAsync(number, token), stopBy, CancellationToken.None);
        if (view?.State == "MERGED")
            return new ToolStopException($"PR #{number} is merged; not making it a draft, and not cleaned up. {reason}", 3, outlastsSignal: true);
        if (view?.State == "CLOSED")
            return new ToolStopException($"PR #{number} is closed; not making it a draft. {reason}");

        var checks = view is null
            ? null
            : (await TryAskAsync(token => gitHub.RequiredChecksAsync(number, token), stopBy, CancellationToken.None)).Answer;
        if (RequiredChecks.Passed(view, checks, sha))
            return new ToolStopException($"not merged, PR #{number} stays ready: every check passed; run land.sh again. {reason}");

        var (undone, _) = await TryAskAsync(
            token => AnsweredAsync(() => gitHub.MarkDraftAsync(number, token)), stopBy, CancellationToken.None);
        if (!undone)
            await SayAsync($"PR #{number} could not be made a draft again");
        return new ToolStopException($"not merged, PR #{number} is a draft again. {reason}");
    }

    /// <summary>Polls until <paramref name="poll"/> ends or the wait for CI times out (<see cref="TimedOutAsync"/>).</summary>
    /// <typeparam name="T">What the wait gives.</typeparam>
    /// <param name="poll">One look.</param>
    /// <param name="timedOut">What the wait gives when it times out.</param>
    /// <param name="ct">A signal.</param>
    private async Task<T> PollAsync<T>(Func<Task<Polled<T>>> poll, Func<Task<T>> timedOut, CancellationToken ct)
    {
        while (true)
        {
            var polled = await poll();
            if (polled.Ended)
                return polled.Value;
            if (await TimedOutAsync(ct))
                return await timedOut();
        }
    }

    private async Task<bool> TimedOutAsync(CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        deadline += TimeSpan.FromTicks(Math.Max((now - last - Poll - Slack).Ticks, 0));
        last = now;
        if (last >= deadline)
            return true;
        await Task.Delay(Poll, clock, ct);
        return false;
    }

    private bool Since(DateTimeOffset created) => since is null || created >= since;

    private static async Task<object?> AnsweredAsync(Func<Task> call)
    {
        await call();
        return null;
    }

    private async Task<T> AskAsync<T>(Func<CancellationToken, Task<T>> call, CancellationToken ct)
        => (await TryAskAsync(call, null, ct)).Answer!;

    private async Task<(bool Answered, T? Answer)> TryAskAsync<T>(
        Func<CancellationToken, Task<T>> call, DateTimeOffset? stopBy, CancellationToken ct)
    {
        T? answer = default;
        string? failing = null;
        GitHubException? refused = null;
        var tried = await RetryAsync(
            async token =>
            {
                try
                {
                    answer = await call(token);
                    if (failing is not null)
                        await SayAsync($"gh {failing} answers again");
                    return Attempt.Done;
                }
                catch (GitHubException e)
                {
                    await ShowAsync(e.Error);
                    if (!e.Unreachable)
                    {
                        refused = e;
                        return Attempt.Stop;
                    }

                    failing = e.Command;
                    return Attempt.Again($"gh {e.Command} failed");
                }
            },
            stopBy,
            ct);
        if (tried == Tried.GaveUp)
            await SayAsync($"gh {failing} still failing; giving up");
        if (refused is not null && stopBy is null)
            throw await StopAsync($"gh {refused.Command} failed, and not for want of reaching GitHub (see above).");
        return (tried == Tried.Done, answer);
    }

    /// <summary>
    /// The one retry policy: tries <paramref name="attempt"/> again every poll while it says so, each reason said once,
    /// until <paramref name="stopBy"/> (never, when <c>null</c>), and returns how the last try ended.
    /// </summary>
    /// <typeparam name="T">How a try ends.</typeparam>
    /// <param name="attempt">One try.</param>
    /// <param name="stopBy">When to give up.</param>
    /// <param name="ct">A signal.</param>
    private async Task<T> RetryAsync<T>(Func<CancellationToken, Task<Retried<T>>> attempt, DateTimeOffset? stopBy, CancellationToken ct)
    {
        var announced = new HashSet<string>();
        while (true)
        {
            var outcome = await attempt(ct);
            if (outcome.Again is not { } reason || clock.GetUtcNow() >= stopBy)
                return outcome.Ending;
            if (announced.Add(reason))
                await SayAsync($"{reason}; trying again every {settings.Poll}s");
            await Task.Delay(Poll, clock, ct);
        }
    }

    private enum Tried
    {
        Done = 0,
        Stopped = 1,
        GaveUp = 2,
    }

    /// <summary>How one try ended: <see cref="Again"/> set when it is tried again, until it gives up.</summary>
    /// <typeparam name="T">How a try ends.</typeparam>
    /// <param name="Ending">How the retries end on this try's outcome.</param>
    /// <param name="Again">Why it is tried again.</param>
    private readonly record struct Retried<T>(T Ending, string? Again);

    private static class Attempt
    {
        public static Retried<Tried> Done => new(Tried.Done, null);

        public static Retried<Tried> Stop => new(Tried.Stopped, null);

        public static Retried<Tried> Again(string reason) => new(Tried.GaveUp, reason);
    }

    private enum MergeCall
    {
        Merged = 0,
        Refused = 1,
        Unreachable = 2,
    }

    private enum MergeEnding
    {
        Done = 0,
        Behind = 1,
        Stopped = 2,
    }

    /// <summary>How the merge ended.</summary>
    /// <param name="Ending">Merged, behind master so merged in again, or stopped.</param>
    /// <param name="Reason">Why landing stops.</param>
    private sealed record MergeEnd(MergeEnding Ending, string? Reason)
    {
        public static MergeEnd Done => new(MergeEnding.Done, null);

        public static MergeEnd Behind => new(MergeEnding.Behind, null);

        public static MergeEnd Stopped(string reason) => new(MergeEnding.Stopped, reason);
    }

    /// <summary>One look of a wait: <see cref="Value"/> once it has ended.</summary>
    /// <typeparam name="T">What the wait gives.</typeparam>
    /// <param name="Ended">Whether the wait is over.</param>
    /// <param name="Value">What it gives.</param>
    private readonly record struct Polled<T>(bool Ended, T Value);

    private static class Polled
    {
        public static Polled<T> Ended<T>(T value) => new(true, value);

        public static Polled<T> Pending<T>() => new(false, default!);
    }

    private sealed record RunOutcome(string Conclusion, string Detail)
    {
        public bool Succeeded => Conclusion == "success";

        public override string ToString() => $"{Conclusion} {Detail}";
    }
}
