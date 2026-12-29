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
/// <item>Waits for both runs, no longer than until a job fails that stops it (<see cref="AwaitedWorkflows.StopsTheLanding"/>), and for
/// every required check, reads <c>## Done</c> again, and squash-merges. A ready PR with
/// nothing to merge in or push whose head already passed every required check and both ready runs is merged without a
/// new run: the CodeQL check alone can pass before its run ends. When master moved while CI ran, it goes back to 1.</item>
/// <item>Removes the worktree and the local branch.</item>
/// </list>
/// <para>
/// Every <c>gh</c> call that cannot reach GitHub is tried again every poll (<see cref="GitHubCalls.RetryAsync"/>): until it
/// answers, the merge call within <see cref="LandSettings.MergeWindow"/> (a refusal while the PR is BLOCKED or UNKNOWN
/// too), and the calls that put the PR back within <see cref="LandingStop.StopBudget"/>. A wait for CI or the required checks ends
/// at <see cref="LandSettings.Timeout"/>, not counting time asleep or with <c>gh</c> failing (<see cref="Deadline"/>).
/// Anything else stops it and puts the PR back to draft, except when its head passed every required check and both
/// ready runs and no run is awaited (it stays ready) or <c>## Done</c> was not accepted yet (it stays as it was). A PR
/// put back to draft has its unfinished CI and CodeQL runs cancelled, except after a failed job: they go on to their end.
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

    private int number;
    private string sha = null!;
    private bool draft;
    private bool armed;

    /// <summary>Whether this landing awaits runs of its own, so a pass the required checks show is an earlier run's.</summary>
    private bool awaiting;

    private DateTimeOffset? since;
    private Deadline deadline = null!;
    private ReadyRuns runs = null!;

    private readonly GitHubCalls calls = new(clock, TimeSpan.FromSeconds(settings.Poll), say, log);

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
        catch (GitHubException e)
        {
            throw await StopAsync($"gh {e.Command} failed, and not for want of reaching GitHub (see above).");
        }

        await calls.SayAsync($"merged PR #{number}");
        await NoteAsync("cleaning up");
        return await CleanUpAsync();
    }

    private Task NoteAsync(string step) => note(number == 0 ? step : $"PR #{number}: {step}");

    private async Task MergeAsync(CancellationToken ct)
    {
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

            await calls.SayAsync($"merged origin/master into {branch}");
            if (!await git.MergesReviewedAsync(ct))
                throw await StopAsync("a merge on this branch changes files its sides did not (above): restore them, commit, and run land.sh again");

            deadline = new Deadline(clock, Poll, TimeSpan.FromSeconds(settings.Timeout));
            sha = await git.HeadAsync(ct);
            runs = new ReadyRuns(gitHub, calls, deadline, clock, Poll, sha);
            var remote = await RemoteHeadAsync(ct);
            var open = await calls.AskAsync(token => gitHub.OpenPullRequestsAsync(branch, token), ct);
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
                throw armed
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
                    await calls.SayAsync("master moved while CI ran; merging it in and running CI again");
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
            await calls.ShowAsync(e.Message);
            throw await StopAsync($"cannot read origin's {branch}");
        }
    }

    private async Task AwaitChecksAsync(string headBeforeMerge, string? remote, CancellationToken ct)
    {
        if (headBeforeMerge == sha
            && RequiredChecks.Passed(
                await calls.AskAsync(token => gitHub.ViewAsync(number, token), ct),
                await calls.AskAsync(token => gitHub.RequiredChecksAsync(number, token), ct),
                sha)
            && await runs.SucceededAsync(null, ct))
        {
            await calls.SayAsync($"PR #{number} already passed CI at {sha}; merging");
            return;
        }

        awaiting = true;
        if (remote == sha)
        {
            await MakeReadyAsync(ct);
        }
        else
        {
            runs.MayBeUnlisted = true;
            if (!await git.PushAsync(branch, ct))
            {
                runs.MayBeUnlisted = false;
                throw await BackToDraftAsync($"Pushing {branch} failed.");
            }

            await calls.SayAsync($"pushed {branch}");
            if (draft)
            {
                if (!await runs.AwaitDraftRunAsync(AwaitedWorkflows.Ci.Workflow, ct) || !await runs.AwaitDraftRunAsync(AwaitedWorkflows.CodeQl.Workflow, ct))
                    throw await BackToDraftAsync("Its draft runs on the pushed head never started.");
                await MakeReadyAsync(ct);
            }
        }

        await calls.SayAsync($"PR #{number} is ready at {sha}; waiting for CI and CodeQL");
        if (await runs.AwaitReadyRunsAsync(since, ct) is { } failed)
            throw await BackToDraftAsync(failed);

        var failing = await AwaitRequiredAsync(ct);
        if (failing is not null)
            throw await BackToDraftAsync($"Required checks: {failing}");
        awaiting = false;
        await calls.SayAsync("every required check passed");
    }

    private async Task<string?> DoneRefusalAsync(CancellationToken ct)
    {
        var done = DoneBlock.Read(await calls.AskAsync(token => gitHub.BodyAsync(number, token), ct));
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
        var seen = (await calls.AskAsync(token => gitHub.ReadyEventsAsync(number, token), ct)).Count;
        if (!draft)
            await calls.AskAsync(token => GitHubCalls.AnsweredAsync(() => gitHub.MarkDraftAsync(number, token)), ct);
        runs.MayBeUnlisted = true;
        await calls.AskAsync(token => GitHubCalls.AnsweredAsync(() => gitHub.MarkReadyAsync(number, token)), ct);
        since = await ReadySinceAsync(seen, ct) ?? throw await BackToDraftAsync("Its ready event could not be read.");
    }

    private Task<DateTimeOffset?> ReadySinceAsync(int seen, CancellationToken ct)
        => deadline.PollAsync(
            async () =>
            {
                var events = await calls.AskAsync(token => gitHub.ReadyEventsAsync(number, token), ct);
                return events.Count > seen ? Polled.Ended<DateTimeOffset?>(events[^1]) : Polled.Pending<DateTimeOffset?>();
            },
            async () =>
            {
                await calls.SayAsync("its ready_for_review event never appeared");
                return null;
            },
            ct);

    private Task<string?> AwaitRequiredAsync(CancellationToken ct)
        => deadline.PollAsync(
            async () =>
            {
                var checks = await calls.AskAsync(token => gitHub.RequiredChecksAsync(number, token), ct);
                if (!RequiredChecks.Settled(checks))
                    return Polled.Pending<string?>();
                var failing = RequiredChecks.Failing(checks);
                return Polled.Ended(failing.Count > 0 ? string.Join("; ", failing) : null);
            },
            () => Task.FromResult<string?>("required checks still pending at the timeout"),
            ct);

    private Task<MergeEnd> MergePullRequestAsync(CancellationToken ct)
        => calls.RetryAsync(
            async token =>
            {
                var call = await MergeOnceAsync(token);
                return MergeTry(call, call == MergeCall.Merged ? null : await calls.AskAsync(viewToken => gitHub.ViewAsync(number, viewToken), token));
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
            await calls.ShowAsync(e.Error);
            return e.Unreachable ? MergeCall.Unreachable : MergeCall.Refused;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            await calls.SayAsync($"gh pr merge did not return within {settings.MergeCall}s");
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
        await calls.SayAsync($"removed {top} and branch {branch}");
        return 0;
    }

    /// <summary>Stops the landing: before <c>## Done</c> was accepted, the PR stays as it is.</summary>
    /// <param name="reason">Why.</param>
    private async Task<ToolStopException> StopAsync(string reason) => armed ? await BackToDraftAsync(reason) : new ToolStopException(reason);

    private Task<ToolStopException> BackToDraftAsync(string reason) => BackToDraftAsync(new StopReason(reason));

    private async Task<ToolStopException> BackToDraftAsync(StopReason reason)
    {
        await NoteAsync("stopping");
        return await new LandingStop(gitHub, calls, clock, Poll).BackToDraftAsync(new StoppedLanding(number, sha, awaiting, runs), reason);
    }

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
}
