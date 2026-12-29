using Anichron.Tools.Done;
using Anichron.Tools.Processes;
using System.Diagnostics;

namespace Anichron.Tools.Land;

/// <summary>Lands a branch on master for <c>scripts/land.sh</c>, whose header gives the exit codes.</summary>
/// <remarks>
/// <list type="number">
/// <item>Merges origin/master. A conflict aborts the merge and stops, so the agent resolves it outside the lock, has
/// it reviewed again and lands again; a merge on the branch that changes a file only its other side changed, or neither
/// did, stops it (<c>scripts/merge-review.sh</c>).</item>
/// <item>Checks the PR's <c>## Done</c> (<see cref="DoneBlock"/>): every verdict DONE, at a reviewed sha that is an
/// ancestor of HEAD followed only by merges that match git's own. Then pushes the branch's one open PR into
/// master, waits until a draft's own runs on the pushed head exist, and marks the draft ready, so its ready runs start
/// once, on that head (with no such PR, or more than one open, it stops; with nothing to push, it only marks the PR
/// ready, a ready one after making it a draft).</item>
/// <item>Waits for both runs, no longer than until a job fails that stops it (<see cref="StopsTheLanding"/>), and for
/// every required check, reads <c>## Done</c> again, and squash-merges. A ready PR with
/// nothing to merge in or push whose head already passed every required check and both ready runs is merged without a
/// new run: the CodeQL check alone can pass before its run ends. When master moved while CI ran, it goes back to 1.</item>
/// <item>Removes the worktree and the local branch.</item>
/// </list>
/// <para>
/// Every <c>gh</c> call that cannot reach GitHub is tried again every poll (<see cref="RetryAsync"/>): until it
/// answers, the merge call within <see cref="LandSettings.MergeWindow"/> (a refusal while the PR is BLOCKED or UNKNOWN
/// too), and the calls that put the PR back within <see cref="StopBudget"/>. A wait for CI or the required checks ends
/// at <see cref="LandSettings.Timeout"/>, not counting time asleep or with <c>gh</c> failing (<see cref="Deadline"/>).
/// Anything else stops it and puts the PR back to draft, except when its head passed every required check and both
/// ready runs and no run is awaited (it stays ready) or <c>## Done</c> was refused on the first round (it stays as it
/// was). A PR put back to draft has its unfinished CI and CodeQL runs cancelled.
/// </para>
/// </remarks>
/// <param name="gitHub">GitHub, through <c>gh</c>.</param>
/// <param name="git">The worktree being landed.</param>
/// <param name="clock">Every clock read and wait.</param>
/// <param name="enterDirectory">Moves the process out of the worktree before removing it.</param>
/// <param name="settings">The waits.</param>
/// <param name="branch">The worktree's branch.</param>
/// <param name="note">Says each step to whoever reads the queue.</param>
/// <param name="say">Where its own lines go.</param>
/// <param name="log">Where what <c>gh</c> printed goes.</param>
internal sealed class Lander(
    IGitHub gitHub, IGit git, TimeProvider clock, Action<string> enterDirectory, LandSettings settings, string branch, NoteStep note, TextWriter say, TextWriter log)
{

    private const string definitionOfDone = "(.claude/docs/definition-of-done.md)";
    private const string signalled = "land.sh was stopped by a signal.";

    /// <summary>The CI workflow, and the job whose run, not skipped, makes a run of it a ready one.</summary>
    internal static (string Workflow, string RootJob) Ci => ("ci.yml", "Changes");

    /// <summary>The CodeQL workflow, and the job whose run, not skipped, makes a run of it a ready one.</summary>
    internal static (string Workflow, string RootJob) CodeQl => ("codeql.yml", "Analyze (C#)");

    /// <summary>What the names of the mutation jobs start with, in either area: a failed one lets its run finish, so one round shows every survivor.</summary>
    internal static IReadOnlyList<string> MutationJobs => ["Mutation", "UI mutation"];

    /// <summary>The CI jobs that report without gating.</summary>
    internal static IReadOnlyList<string> NotGatingJobs => ["Schema diagram"];

    /// <summary>The CI job that fails in a run a newer one replaced too, just before that run ends.</summary>
    internal static string GateJob => "CI gate";

    private int number;
    private string sha = null!;
    private bool draft;
    private bool armed;

    /// <summary>Whether a run this landing started may not be listed by GitHub yet.</summary>
    private bool runsMayBeUnlisted;

    /// <summary>Whether this landing awaits runs of its own, so a pass the required checks show is an earlier run's.</summary>
    private bool awaiting;

    /// <summary>The runs the pushed head had as a draft: one can share its second with the ready event.</summary>
    private readonly HashSet<long> draftRuns = [];

    private DateTimeOffset? since;
    private Deadline deadline = null!;

    private static TimeSpan StopBudget => TimeSpan.FromSeconds(600);

    /// <summary>How long a stop looks for runs GitHub has not listed yet.</summary>
    private static TimeSpan LateRuns => TimeSpan.FromSeconds(60);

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
        await NoteAsync("cleaning up");
        return await CleanUpAsync();
    }

    private Task SayAsync(string message) => say.WriteLineAsync(message);

    private Task NoteAsync(string step) => note(number == 0 ? step : $"PR #{number}: {step}");

    private Task ShowAsync(string text) => log.WriteLineAsync(text);

    private async Task MergeAsync(CancellationToken ct)
    {
        var again = false;
        while (true)
        {
            await NoteAsync("merging master");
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

            deadline = new Deadline(clock, Poll, TimeSpan.FromSeconds(settings.Timeout));
            sha = await git.HeadAsync(ct);
            var remote = await RemoteHeadAsync(ct);
            var open = await AskAsync(token => gitHub.OpenPullRequestsAsync(branch, token), ct);
            if (Preflight.OpenRefusal(branch, open) is { } refused)
                throw await StopAsync(refused);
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
            await NoteAsync("waiting for CI");
            await AwaitChecksAsync(headBeforeMerge, remote, ct);

            refusal = await DoneRefusalAsync(ct);
            if (refusal is not null)
                throw await BackToDraftAsync($"{refusal} {definitionOfDone}");
            await NoteAsync("merging the PR");
            switch (await MergePullRequestAsync(ct))
            {
                case MergeEnd.Done:
                    return;
                case MergeEnd.Stopped stopped:
                    throw await BackToDraftAsync(stopped.Reason);
                case MergeEnd.Behind:
                    again = true;
                    await SayAsync("master moved while CI ran; merging it in and running CI again");
                    break;
                default:
                    throw new UnreachableException();
            }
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
                sha)
            && await ReadyRunsSucceededAsync(null, ct))
        {
            await SayAsync($"PR #{number} already passed CI at {sha}; merging");
            return;
        }

        awaiting = true;
        if (remote == sha)
        {
            await MakeReadyAsync(ct);
        }
        else
        {
            runsMayBeUnlisted = true;
            if (!await git.PushAsync(branch, ct))
            {
                runsMayBeUnlisted = false;
                throw await BackToDraftAsync($"Pushing {branch} failed.");
            }

            await SayAsync($"pushed {branch}");
            if (draft)
            {
                if (!await AwaitDraftRunAsync(Ci.Workflow, ct) || !await AwaitDraftRunAsync(CodeQl.Workflow, ct))
                    throw await BackToDraftAsync("Its draft runs on the pushed head never started.");
                await MakeReadyAsync(ct);
            }
        }

        await SayAsync($"PR #{number} is ready at {sha}; waiting for CI and CodeQL");
        if (await AwaitRunsAsync(ct) is { } failed)
            throw await BackToDraftAsync(failed);

        var failing = await AwaitRequiredAsync(ct);
        if (failing is not null)
            throw await BackToDraftAsync($"Required checks: {failing}");
        awaiting = false;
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

        ReviewedChange change;
        try
        {
            change = await git.ChangeSinceAsync(reviewed, ct);
        }
        catch (MergeReviewException)
        {
            return "scripts/merge-review.sh --resolved failed (above), so the merges after the reviewed commit are unchecked";
        }

        if (change.Commits.Count > 0)
            return $"commits other than merges follow the reviewed one: {string.Join("; ", change.Commits.Select(commit => $"{commit.Short} {commit.Subject}"))}; run the dod-reviewer again";
        return change.Merges.Count > 0
            ? $"merges after the reviewed commit differ from git's own (scripts/merge-review.sh prints them): {string.Join(", ", change.Merges.Select(merge => merge.Short))}; run the dod-reviewer again"
            : null;
    }

    private async Task MakeReadyAsync(CancellationToken ct)
    {
        var seen = (await AskAsync(token => gitHub.ReadyEventsAsync(number, token), ct)).Count;
        if (!draft)
            await AskAsync(token => AnsweredAsync(() => gitHub.MarkDraftAsync(number, token)), ct);
        runsMayBeUnlisted = true;
        await AskAsync(token => AnsweredAsync(() => gitHub.MarkReadyAsync(number, token)), ct);
        since = await ReadySinceAsync(seen, ct) ?? throw await BackToDraftAsync("Its ready event could not be read.");
    }

    private Task<DateTimeOffset?> ReadySinceAsync(int seen, CancellationToken ct)
        => deadline.PollAsync(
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

    /// <summary>Waits until the draft's run of <paramref name="workflow"/> on the pushed head exists.</summary>
    /// <param name="workflow">The workflow file name.</param>
    /// <param name="ct">A signal.</param>
    private Task<bool> AwaitDraftRunAsync(string workflow, CancellationToken ct)
        => deadline.PollAsync(
            async () =>
            {
                var runs = await AskAsync(token => ListAsync(workflow, token), ct);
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
    /// <param name="ct">A signal.</param>
    private Task<string?> AwaitRunsAsync(CancellationToken ct)
    {
        var ci = new FollowedRun(this, Ci);
        var codeQl = new FollowedRun(this, CodeQl);
        return deadline.PollAsync(
            async () =>
            {
                await ci.LookAsync(ct);
                await codeQl.LookAsync(ct);
                if (ci.Found && codeQl.Found)
                    runsMayBeUnlisted = false;
                if (ci.Outcome is { Succeeded: false } || codeQl.Outcome is { Succeeded: false })
                    return Polled.Ended<string?>(Standing(run => run.Unfinished));
                return ci.Outcome is null || codeQl.Outcome is null ? Polled.Pending<string?>() : Polled.Ended<string?>(null);
            },
            () => Task.FromResult<string?>(Standing(run => run.TimedOut)),
            ct);

        string Standing(Func<FollowedRun, RunOutcome> without) => $"CI: {ci.Outcome ?? without(ci)}. CodeQL: {codeQl.Outcome ?? without(codeQl)}";
    }

    /// <summary>Whether the newest ready run of each workflow on the pushed head ended in success.</summary>
    /// <param name="stopBy">For a stop, when to give up on a GitHub that cannot be reached; a run that cannot be read has then not succeeded.</param>
    /// <param name="ct">A signal.</param>
    private async Task<bool> ReadyRunsSucceededAsync(DateTimeOffset? stopBy, CancellationToken ct)
        => await new FollowedRun(this, Ci).SucceededAsync(stopBy, ct) && await new FollowedRun(this, CodeQl).SucceededAsync(stopBy, ct);

    /// <summary>Whether a failed <paramref name="job"/> stops the landing before its run ends.</summary>
    /// <param name="job">The job's name.</param>
    internal static bool StopsTheLanding(string job)
        => job != GateJob && !NotGatingJobs.Contains(job) && !MutationJobs.Any(name => job.StartsWith(name, StringComparison.Ordinal));

    private Task<IReadOnlyList<WorkflowRunSummary>> ListAsync(string workflow, CancellationToken ct) => gitHub.RunsAsync(workflow, sha, ct);

    private async Task<WorkflowRun?> RunAsync(long id, DateTimeOffset? stopBy, CancellationToken ct)
        => (await TryAskAsync(token => gitHub.RunAsync(id, token), stopBy, ct)).Answer;

    private Task<string?> AwaitRequiredAsync(CancellationToken ct)
        => deadline.PollAsync(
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

    /// <summary>How one merge try ends, and why it is tried again.</summary>
    /// <param name="call">How the merge call ended.</param>
    /// <param name="view">The PR after a merge call that did not merge.</param>
    private Retried<MergeEnd> MergeTry(MergeCall call, PullRequestView? view)
    {
        const string unreachable = "gh pr merge could not reach GitHub";
        var refused = $"GitHub refused the merge (merge state {view?.MergeStateStatus}, gh's reason above).";
        return (call, view) switch
        {
            (MergeCall.Merged, _) or (_, { State: "MERGED" }) => new Retried<MergeEnd>(new MergeEnd.Done()),
            (MergeCall.Unreachable, { MergeStateStatus: "BEHIND" }) => new Again<MergeEnd>(unreachable, new MergeEnd.Behind()),
            (MergeCall.Unreachable, _) => new Again<MergeEnd>(
                unreachable, new MergeEnd.Stopped($"{unreachable} within {settings.MergeWindow}s (gh's reason above).")),
            (_, { MergeStateStatus: "BEHIND" }) => new Retried<MergeEnd>(new MergeEnd.Behind()),
            (_, { MergeStateStatus: "BLOCKED" or "UNKNOWN" }) => new Again<MergeEnd>(
                $"GitHub refused the merge of a {view.MergeStateStatus} PR", new MergeEnd.Stopped(refused)),
            _ => new Retried<MergeEnd>(new MergeEnd.Stopped(refused)),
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

    /// <summary>Puts the PR back to draft and cancels its unfinished runs, unless its head passed every required check and both ready runs and it awaits no new run.</summary>
    /// <param name="reason">Why the landing stops.</param>
    private async Task<ToolStopException> BackToDraftAsync(string reason)
    {
        await NoteAsync("stopping");
        var stopped = clock.GetUtcNow();
        var stopBy = stopped + StopBudget;
        var (_, view) = await TryAskAsync(token => gitHub.ViewAsync(number, token), stopBy, CancellationToken.None);
        if (view?.State == "MERGED")
            return new ToolStopException($"PR #{number} is merged; not making it a draft, and not cleaned up. {reason}", 3, outlastsSignal: true);
        if (view?.State == "CLOSED")
            return new ToolStopException($"PR #{number} is closed; not making it a draft. {reason}");

        var checks = view is null || awaiting
            ? null
            : (await TryAskAsync(token => gitHub.RequiredChecksAsync(number, token), stopBy, CancellationToken.None)).Answer;
        if (RequiredChecks.Passed(view, checks, sha) && await ReadyRunsSucceededAsync(stopBy, CancellationToken.None))
            return new ToolStopException($"not merged, PR #{number} stays ready: every check passed; run land.sh again. {reason}");

        var (undone, _) = await TryAskAsync(
            token => AnsweredAsync(() => gitHub.MarkDraftAsync(number, token)), stopBy, CancellationToken.None);
        if (!undone)
            await SayAsync($"PR #{number} could not be made a draft again");
        await CancelRunsAsync(new HashSet<string>([view?.HeadRefOid ?? sha, sha]), stopped + (runsMayBeUnlisted ? LateRuns : TimeSpan.Zero), stopBy);
        return new ToolStopException($"not merged, PR #{number} is a draft again. {reason}");
    }

    /// <summary>
    /// Cancels the unfinished CI and CodeQL runs of <paramref name="heads"/>, each once, without waiting for them to end.
    /// Looks at least once, and every poll until <paramref name="lookUntil"/>, whatever it cancelled: that can be an older
    /// run than the one not listed yet.
    /// </summary>
    /// <param name="heads">The PR's head on GitHub, and the one landed.</param>
    /// <param name="lookUntil">When to stop looking for runs not listed yet.</param>
    /// <param name="stopBy">When to give up on a GitHub that cannot be reached.</param>
    private async Task CancelRunsAsync(IReadOnlyCollection<string> heads, DateTimeOffset lookUntil, DateTimeOffset stopBy)
    {
        var asked = new HashSet<long>();
        while (true)
        {
            foreach (var head in heads)
            {
                await CancelListedAsync(Ci.Workflow, head, asked, stopBy);
                await CancelListedAsync(CodeQl.Workflow, head, asked, stopBy);
            }

            if (clock.GetUtcNow() >= lookUntil)
                return;
            await Task.Delay(Poll, clock);
        }
    }

    private async Task CancelListedAsync(string workflow, string head, HashSet<long> asked, DateTimeOffset stopBy)
    {
        var name = ShortName(workflow);
        var (listed, runs) = await TryAskAsync(token => gitHub.RunsAsync(workflow, head, token), stopBy, CancellationToken.None);
        if (!listed)
        {
            await SayAsync($"the {name} runs could not be listed; cancel PR #{number}'s unfinished runs by hand");
            return;
        }

        foreach (var id in runs!.Where(run => run.Status != "completed").Select(run => run.DatabaseId).Where(asked.Add))
        {
            var (cancelled, _) = await TryAskAsync(
                token => AnsweredAsync(() => gitHub.CancelRunAsync(id, token)), stopBy, CancellationToken.None);
            await SayAsync(cancelled ? $"cancelled {name} run {id}" : $"{name} run {id} could not be cancelled");
        }
    }

    private static string ShortName(string workflow) => Path.GetFileNameWithoutExtension(workflow);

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
                    return new Retried<Tried>(Tried.Done);
                }
                catch (GitHubException e)
                {
                    await ShowAsync(e.Error);
                    if (!e.Unreachable)
                    {
                        refused = e;
                        return new Retried<Tried>(Tried.Stopped);
                    }

                    failing = e.Command;
                    return new Again<Tried>($"gh {e.Command} failed", Tried.GaveUp);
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
            if (outcome is not Again<T> again || clock.GetUtcNow() >= stopBy)
                return outcome.Ending;
            if (announced.Add(again.Reason))
                await SayAsync($"{again.Reason}; trying again every {settings.Poll}s");
            await Task.Delay(Poll, clock, ct);
        }
    }

    private enum Tried
    {
        Done = 0,
        Stopped = 1,
        GaveUp = 2,
    }

    /// <summary>How one try ended.</summary>
    /// <typeparam name="T">How the retries end.</typeparam>
    /// <param name="Ending">How they end when this try is the last.</param>
    private record Retried<T>(T Ending);

    /// <summary>A try to be made again.</summary>
    /// <typeparam name="T">How the retries end.</typeparam>
    /// <param name="Reason">Why it is tried again.</param>
    /// <param name="Ending">How they end when there is no time left for another.</param>
    private sealed record Again<T>(string Reason, T Ending) : Retried<T>(Ending);

    private enum MergeCall
    {
        Merged = 0,
        Refused = 1,
        Unreachable = 2,
    }

    /// <summary>How the merge ended.</summary>
    private abstract record MergeEnd
    {
        public sealed record Done : MergeEnd;

        public sealed record Behind : MergeEnd;

        public sealed record Stopped(string Reason) : MergeEnd;
    }

    /// <summary>The ready run of one workflow on the pushed head, and the newer one that replaces it when it is cancelled.</summary>
    /// <param name="lander">The landing.</param>
    /// <param name="awaited">The workflow, and the job that makes a run of it a ready one.</param>
    private sealed class FollowedRun(Lander lander, (string Workflow, string RootJob) awaited)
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

        /// <summary>
        /// Whether the newest ready run, whenever it was created, ended in success. One that lists no job yet may be a
        /// ready one, so it counts as not succeeded.
        /// </summary>
        /// <param name="stopBy">As <see cref="ReadyRunsSucceededAsync"/> takes it.</param>
        /// <param name="ct">A signal.</param>
        public async Task<bool> SucceededAsync(DateTimeOffset? stopBy, CancellationToken ct)
            => await NewestAsync(null, run => run.Jobs.Count == 0 || IsReady(run), stopBy, ct) is { Run.Conclusion: "success" };

        /// <summary>Looks at the run once, unless its outcome is known, and says which of its jobs finished.</summary>
        /// <param name="ct">A signal.</param>
        public async Task LookAsync(CancellationToken ct)
        {
            while (Outcome is null && (id ??= (await NewestAsync(lander.since, IsReady, null, ct))?.Id) is { } current)
            {
                var run = (await lander.RunAsync(current, null, ct))!;
                url = run.Url;
                await ReportAsync(run);
                if (run.Status != "completed")
                {
                    var failed = run.Jobs.Where(job => job is { Status: "completed", Conclusion: "failure" }).Select(job => job.Name).ToList();
                    if (failed.Exists(StopsTheLanding))
                        Outcome = new RunOutcome("failed", $"{run.Url} ({string.Join(", ", failed)})");
                    return;
                }

                skip.Add(current);
                id = run.Conclusion == "cancelled" ? (await NewestAsync(run.CreatedAt, IsReady, null, ct))?.Id : null;
                if (id is null)
                    Outcome = new RunOutcome(run.Conclusion ?? "null", run.Url);
            }
        }

        private bool IsReady(WorkflowRun run) => run.Jobs.Any(job => job.Name == awaited.RootJob && job.Conclusion != "skipped");

        private async Task<(long Id, WorkflowRun Run)?> NewestAsync(
            DateTimeOffset? from, Func<WorkflowRun, bool> counts, DateTimeOffset? stopBy, CancellationToken ct)
        {
            var (_, runs) = await lander.TryAskAsync(token => lander.ListAsync(awaited.Workflow, token), stopBy, ct);
            var candidates = (runs ?? [])
                .Where(run => from is null || run.CreatedAt >= from)
                .OrderByDescending(run => run.CreatedAt)
                .Select(run => run.DatabaseId)
                .Where(listed => !skip.Contains(listed) && !lander.draftRuns.Contains(listed));
            foreach (var candidate in candidates)
            {
                var run = await lander.RunAsync(candidate, stopBy, ct);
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
                await lander.SayAsync($"{ShortName(awaited.Workflow)}: {job}");
        }
    }

    private sealed record RunOutcome(string Conclusion, string Detail)
    {
        public bool Succeeded => Conclusion == "success";

        public override string ToString() => $"{Conclusion} {Detail}";
    }
}
