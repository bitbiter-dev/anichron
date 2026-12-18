namespace Anichron.Tools.Land;

/// <summary>Lands a branch on master, as <c>scripts/land.sh</c>'s header describes.</summary>
/// <param name="gitHub">The PR, its runs and checks.</param>
/// <param name="git">The worktree being landed.</param>
/// <param name="clock">Every clock read and wait.</param>
/// <param name="settings">The waits.</param>
/// <param name="branch">The worktree's branch.</param>
/// <param name="log">Where the <c>land: </c> lines go.</param>
internal sealed class Lander(
    IGitHub gitHub, IGit git, TimeProvider clock, LandSettings settings, string branch, TextWriter log)
{
    private const string definitionOfDone = "(.claude/docs/definition-of-done.md)";
    private const string signalled = "land.sh was stopped by a signal.";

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
    /// <exception cref="LandStopException">Not landed, or not cleaned up, with the exit code.</exception>
    public async Task<int> LandAsync(CancellationToken ct)
    {
        try
        {
            await MergeAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw armed ? await BackToDraftAsync(signalled) : new LandStopException(signalled);
        }
        catch (GitException e)
        {
            throw await StopAsync(e.Message);
        }

        await SayAsync($"merged PR #{number}");
        return await CleanUpAsync();
    }

    private Task SayAsync(string message) => log.WriteLineAsync($"land: {message}");

    private Task ShowAsync(string text) => log.WriteLineAsync(text);

    private async Task MergeAsync(CancellationToken ct)
    {
        var again = false;
        while (true)
        {
            var headBeforeMerge = await git.HeadAsync();
            if (!await git.FetchMasterAsync())
                throw await StopAsync("cannot fetch origin/master");
            if (!await git.MergeMasterAsync())
            {
                throw await StopAsync(
                    "merging origin/master failed (see above). Merge it yourself and resolve the conflict, run the tests you touched, run scripts/merge-review.sh and check every hunk it prints against both sides, commit, push, run the dod-reviewer again, and run land.sh again");
            }

            await SayAsync($"merged origin/master into {branch}");
            if (!await git.MergesReviewedAsync())
                throw await StopAsync("a merge on this branch changes files its sides did not (above): restore them, commit, and run land.sh again");

            last = clock.GetUtcNow();
            deadline = last + TimeSpan.FromSeconds(settings.Timeout);
            sha = await git.HeadAsync();
            var remote = await RemoteHeadAsync();
            var open = await AskAsync(token => gitHub.OpenPullRequestsAsync(branch, token), ct);
            if (open.Count == 0)
                throw new LandStopException($"{branch} has no open PR: open the draft PR with ## Done first {definitionOfDone}");
            number = open[0].Number;
            draft = open[0].IsDraft;
            since = null;

            var refusal = await DoneRefusalAsync(ct);
            if (refusal is not null)
            {
                throw again
                    ? await BackToDraftAsync($"{refusal} {definitionOfDone}")
                    : new LandStopException($"not landing PR #{number}: {refusal} {definitionOfDone}");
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
                if (ended is null)
                    return;
                if (ended.State != "BEHIND")
                {
                    throw await BackToDraftAsync(ended.Call == MergeCall.Unreachable
                        ? $"gh pr merge could not reach GitHub within {settings.MergeWindow}s (gh's reason above)."
                        : $"GitHub refused the merge (merge state {ended.State}, gh's reason above).");
                }
            }

            again = true;
            await SayAsync("master moved while CI ran; merging it in and running CI again");
        }
    }

    private async Task<string?> RemoteHeadAsync()
    {
        try
        {
            return await git.RemoteHeadAsync(branch);
        }
        catch (GitException e)
        {
            await ShowAsync(e.Message);
            throw await StopAsync($"cannot read origin's {branch}");
        }
    }

    private async Task AwaitChecksAsync(string headBeforeMerge, string? remote, CancellationToken ct)
    {
        var view = headBeforeMerge == sha
            ? await AskAsync(token => gitHub.ViewAsync(number, token), ct)
            : null;
        if (RequiredChecks.Passed(view, sha))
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
            if (draft && remote is not null && await git.MergesCleanlyAsync(remote))
            {
                await MakeReadyAsync(ct);
                if (!await AwaitStartedAsync("ci.yml", remote, ct) || !await AwaitStartedAsync("codeql.yml", remote, ct))
                    throw await BackToDraftAsync("Its ready runs on the old head never started.");
                since = null;
                draft = false;
            }

            if (!await git.PushAsync(branch))
                throw await BackToDraftAsync($"Pushing {branch} failed.");
            await SayAsync($"pushed {branch}");
            if (draft)
                await MakeReadyAsync(ct);
        }

        await SayAsync($"PR #{number} is ready at {sha}; waiting for CI and CodeQL");
        var ci = await AwaitRunAsync("ci.yml", "Changes", ct);
        var codeQl = await AwaitRunAsync("codeql.yml", "Analyze (C#)", ct);
        if (!ci.Succeeded || !codeQl.Succeeded)
            throw await BackToDraftAsync($"CI: {ci}. CodeQL: {codeQl}");

        var failing = await AwaitRequiredAsync(ct);
        if (failing is not null)
            throw await BackToDraftAsync($"Required checks: {failing}");
        await SayAsync("every required check passed");
    }

    private async Task<string?> DoneRefusalAsync(CancellationToken ct)
    {
        var done = DoneSection.Read(await AskAsync(token => gitHub.BodyAsync(number, token), ct));
        if (done.Reviewed is not { } reviewed)
            return done.Refusal;
        if (!await git.IsAncestorOfHeadAsync(reviewed))
            return $"the reviewed commit {reviewed} is not an ancestor of HEAD";

        var after = await git.CommitsAfterAsync(reviewed);
        if (after.Count > 0)
            return $"commits other than merges follow the reviewed one: {string.Join("; ", after)}; run the dod-reviewer again";

        IReadOnlyList<string> resolved;
        try
        {
            resolved = await git.ResolvedMergesAsync(reviewed);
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

    private async Task<DateTimeOffset?> ReadySinceAsync(int seen, CancellationToken ct)
    {
        while (true)
        {
            var events = await AskAsync(token => gitHub.ReadyEventsAsync(number, token), ct);
            if (events.Count > seen)
                return events[^1];
            if (await TimedOutAsync(ct))
            {
                await SayAsync("its ready_for_review event never appeared");
                return null;
            }
        }
    }

    private async Task<bool> AwaitStartedAsync(string workflow, string head, CancellationToken ct)
    {
        while (true)
        {
            var runs = await AskAsync(token => gitHub.RunsAsync(workflow, head, token), ct);
            if (runs.Any(run => Since(run.CreatedAt)))
                return true;
            if (await TimedOutAsync(ct))
            {
                await SayAsync($"{workflow} never started on {head}");
                return false;
            }
        }
    }

    private async Task<RunOutcome> AwaitRunAsync(string workflow, string rootJob, CancellationToken ct)
    {
        long? id = null;
        var skip = new HashSet<long>();
        var reported = new HashSet<string>();
        var name = Path.GetFileNameWithoutExtension(workflow);
        while (true)
        {
            id ??= await ReadyRunAsync(workflow, since, rootJob, skip, ct);
            if (id is { } current)
            {
                var run = await AskAsync(token => gitHub.RunAsync(current, token), ct);
                var finished = run.Jobs
                    .Where(job => job.Status == "completed" && job.Conclusion != "skipped")
                    .Select(job => $"{job.Name}: {job.Conclusion}");
                foreach (var job in finished.Where(reported.Add))
                    await SayAsync($"{name}: {job}");

                if (run.Status == "completed")
                {
                    skip.Add(current);
                    if (run.Conclusion == "cancelled" && await ReadyRunAsync(workflow, run.CreatedAt, rootJob, skip, ct) is { } newer)
                    {
                        id = newer;
                        continue;
                    }

                    return new RunOutcome(run.Conclusion ?? "null", run.Url);
                }
            }

            if (await TimedOutAsync(ct))
                return new RunOutcome("timed-out", id?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "no-run");
        }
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

    private async Task<string?> AwaitRequiredAsync(CancellationToken ct)
    {
        while (true)
        {
            var checks = await AskAsync(token => gitHub.RequiredChecksAsync(number, token), ct);
            if (checks.Count > 0 && checks.All(check => check.Bucket != "pending"))
            {
                var failing = checks.Where(check => check.Bucket is "fail" or "cancel").Select(check => $"{check.Name}: {check.Bucket}").ToList();
                return failing.Count > 0 ? string.Join("; ", failing) : null;
            }

            if (await TimedOutAsync(ct))
                return "required checks still pending at the timeout";
        }
    }

    private async Task<MergeEnd?> MergePullRequestAsync(CancellationToken ct)
    {
        var retryUntil = clock.GetUtcNow() + TimeSpan.FromSeconds(settings.MergeWindow);
        var announced = new HashSet<MergeCall>();
        MergeCall call;
        while ((call = await MergeOnceAsync(ct)) != MergeCall.Merged)
        {
            var view = await AskAsync(token => gitHub.ViewAsync(number, token), ct);
            if (view.State == "MERGED")
                break;
            var retries = call == MergeCall.Unreachable || view.MergeStateStatus is "BLOCKED" or "UNKNOWN";
            if (!retries || clock.GetUtcNow() >= retryUntil)
                return new MergeEnd(call, view.MergeStateStatus);
            if (announced.Add(call))
            {
                await SayAsync(call == MergeCall.Unreachable
                    ? $"gh pr merge could not reach GitHub; trying again every {settings.Poll}s"
                    : $"GitHub refused the merge of a {view.MergeStateStatus} PR; trying again every {settings.Poll}s");
            }

            await Task.Delay(Poll, clock, ct);
        }

        return null;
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
            await ShowAsync(e.Message);
            return e.Unreachable ? MergeCall.Unreachable : MergeCall.Refused;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            await SayAsync($"gh pr merge did not return within {settings.MergeCall}s");
            return MergeCall.Refused;
        }
    }

    private async Task<int> CleanUpAsync()
    {
        string top;
        try
        {
            top = await git.TopLevelAsync();
        }
        catch (GitException)
        {
            throw new LandStopException($"merged PR #{number}, but cannot find the worktree to remove", 3);
        }

        string main;
        try
        {
            main = await git.MainCheckoutAsync();
        }
        catch (GitException)
        {
            throw new LandStopException($"merged PR #{number}, but cannot reach the main checkout to clean up", 3);
        }

        if (top != main)
        {
            if (!await git.RemoveWorktreeAsync(main, top))
                throw new LandStopException($"merged PR #{number}, but removing {top} failed", 3);
            if (!await git.DeleteBranchAsync(main, branch))
                throw new LandStopException($"merged PR #{number}, but deleting branch {branch} failed", 3);
        }

        if (!await git.PruneAsync(main))
            throw new LandStopException($"merged PR #{number} and removed {top}, but git fetch --prune failed", 3);
        await SayAsync($"removed {top} and branch {branch}");
        return 0;
    }

    private async Task<LandStopException> StopAsync(string reason)
        => number == 0 ? new LandStopException(reason) : await BackToDraftAsync(reason);

    private async Task<LandStopException> BackToDraftAsync(string reason)
    {
        var stopBy = clock.GetUtcNow() + StopBudget;
        var (_, view) = await TryAskAsync(token => gitHub.ViewAsync(number, token), stopBy, CancellationToken.None);
        if (view?.State == "MERGED")
            return new LandStopException($"PR #{number} is merged; not making it a draft, and not cleaned up. {reason}", 3);
        if (view?.State == "CLOSED")
            return new LandStopException($"PR #{number} is closed; not making it a draft. {reason}");

        if (RequiredChecks.Passed(view, sha))
            return new LandStopException($"not merged, PR #{number} stays ready: every check passed; run land.sh again. {reason}");

        var (undone, _) = await TryAskAsync(
            token => AnsweredAsync(() => gitHub.MarkDraftAsync(number, token)), stopBy, CancellationToken.None);
        if (!undone)
            await SayAsync($"PR #{number} could not be made a draft again");
        return new LandStopException($"not merged, PR #{number} is a draft again. {reason}");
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
        string? failing = null;
        while (true)
        {
            try
            {
                var answer = await call(ct);
                if (failing is not null)
                    await SayAsync($"gh {failing} answers again");
                return (true, answer);
            }
            catch (GitHubException e)
            {
                await ShowAsync(e.Message);
                if (!e.Unreachable)
                {
                    if (stopBy is null)
                        throw await StopAsync($"gh {e.Command} failed, and not for want of reaching GitHub (see above).");
                    return (false, default);
                }

                if (clock.GetUtcNow() >= stopBy)
                {
                    await SayAsync($"gh {e.Command} still failing; giving up");
                    return (false, default);
                }

                if (failing is null)
                    await SayAsync($"gh {e.Command} failed; trying again every {settings.Poll}s");
                failing = e.Command;
                await Task.Delay(Poll, clock, ct);
            }
        }
    }

    private enum MergeCall
    {
        Merged = 0,
        Refused = 1,
        Unreachable = 2,
    }

    private sealed record MergeEnd(MergeCall Call, string State);

    private sealed record RunOutcome(string Conclusion, string Detail)
    {
        public bool Succeeded => Conclusion == "success";

        public override string ToString() => $"{Conclusion} {Detail}";
    }
}
