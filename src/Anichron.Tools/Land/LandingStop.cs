namespace Anichron.Tools.Land;

/// <summary>What a stop has to know of the landing it ends.</summary>
/// <param name="Number">The PR.</param>
/// <param name="Sha">The head being landed.</param>
/// <param name="AwaitsRuns">Whether it awaits runs of its own, so a pass the required checks show is an earlier run's.</param>
/// <param name="Runs">The runs of that head.</param>
internal sealed record StoppedLanding(int Number, string Sha, bool AwaitsRuns, ReadyRuns Runs);

/// <summary>Why a landing stops.</summary>
/// <param name="Text">The reason, as its last line gives it.</param>
internal record StopReason(string Text)
{
    /// <summary>A CI or CodeQL job failed.</summary>
    /// <param name="Text">The reason, as its last line gives it.</param>
    /// <param name="StillGoing">The runs seen that have not ended.</param>
    public sealed record FailedJob(string Text, IReadOnlyList<UnfinishedRun> StillGoing) : StopReason(Text);
}

/// <summary>Ends a landing whose <c>## Done</c> was accepted.</summary>
/// <param name="gitHub">GitHub, through <c>gh</c>.</param>
/// <param name="calls">Asks it.</param>
/// <param name="clock">Every clock read and wait.</param>
/// <param name="poll">The wait between two looks for runs.</param>
internal sealed class LandingStop(IGitHub gitHub, GitHubCalls calls, TimeProvider clock, TimeSpan poll)
{
    /// <summary>How long a stop goes on trying a GitHub that cannot be reached.</summary>
    public static TimeSpan StopBudget => TimeSpan.FromSeconds(600);

    /// <summary>The exit code of a stop after a failed job whose runs go on.</summary>
    private const int exitWithRunsGoingOn = 4;

    /// <summary>How long a stop looks for runs GitHub has not listed yet.</summary>
    private static TimeSpan LateRuns => TimeSpan.FromSeconds(60);

    /// <summary>
    /// Puts the PR back to draft, unless its head passed every required check and both ready runs and it awaits no new
    /// run. Then cancels its unfinished runs, except after a failed job: they go on to their end, so one round shows
    /// everything that fails, and it says how to wait for each.
    /// </summary>
    /// <param name="landing">What it stops.</param>
    /// <param name="reason">Why the landing stops.</param>
    public async Task<ToolStopException> BackToDraftAsync(StoppedLanding landing, StopReason reason)
    {
        var (number, sha, awaiting, runs) = landing;
        var stopped = clock.GetUtcNow();
        var stopBy = stopped + StopBudget;
        var (_, view) = await calls.TryAskAsync(token => gitHub.ViewAsync(number, token), stopBy, CancellationToken.None);
        if (view?.State == "MERGED")
            return new ToolStopException($"PR #{number} is merged; not making it a draft, and not cleaned up. {reason.Text}", 3, outlastsSignal: true);
        if (view?.State == "CLOSED")
            return new ToolStopException($"PR #{number} is closed; not making it a draft. {reason.Text}");

        var checks = view is null || awaiting
            ? null
            : (await calls.TryAskAsync(token => gitHub.RequiredChecksAsync(number, token), stopBy, CancellationToken.None)).Answer;
        if (RequiredChecks.Passed(view, checks, sha) && await runs.SucceededAsync(stopBy, CancellationToken.None))
            return new ToolStopException($"not merged, PR #{number} stays ready: every check passed; run land.sh again. {reason.Text}");

        var (undone, _) = await calls.TryAskAsync(
            token => GitHubCalls.AnsweredAsync(() => gitHub.MarkDraftAsync(number, token)), stopBy, CancellationToken.None);
        var standing = undone ? "is a draft again" : "could not be made a draft again";
        var stop = $"not merged, PR #{number} {standing}. {reason.Text}";
        if (reason is StopReason.FailedJob { StillGoing: var going })
        {
            foreach (var run in going)
                await calls.SayAsync($"{run.Name} run {run.Id} goes on to its end; wait for it in the background: gh run watch {run.Id} --interval 60");
            return new ToolStopException(stop, going.Count > 0 ? exitWithRunsGoingOn : 1);
        }

        await CancelRunsAsync(number, new HashSet<string>([view?.HeadRefOid ?? sha, sha]), stopped + (runs.MayBeUnlisted ? LateRuns : TimeSpan.Zero), stopBy);
        return new ToolStopException(stop);
    }

    /// <summary>
    /// Cancels the unfinished CI and CodeQL runs of <paramref name="heads"/>, each once, without waiting for them to end.
    /// Looks at least once, and every poll until <paramref name="lookUntil"/>, whatever it cancelled: that can be an older
    /// run than the one not listed yet.
    /// </summary>
    /// <param name="number">The PR.</param>
    /// <param name="heads">The PR's head on GitHub, and the one landed.</param>
    /// <param name="lookUntil">When to stop looking for runs not listed yet.</param>
    /// <param name="stopBy">When to give up on a GitHub that cannot be reached.</param>
    private async Task CancelRunsAsync(int number, IReadOnlyCollection<string> heads, DateTimeOffset lookUntil, DateTimeOffset stopBy)
    {
        var asked = new HashSet<long>();
        while (true)
        {
            foreach (var head in heads)
            {
                await CancelListedAsync(number, AwaitedWorkflows.Ci.Workflow, head, asked, stopBy);
                await CancelListedAsync(number, AwaitedWorkflows.CodeQl.Workflow, head, asked, stopBy);
            }

            if (clock.GetUtcNow() >= lookUntil)
                return;
            await Task.Delay(poll, clock);
        }
    }

    private async Task CancelListedAsync(int number, string workflow, string head, HashSet<long> asked, DateTimeOffset stopBy)
    {
        var name = AwaitedWorkflows.ShortName(workflow);
        var (listed, runs) = await calls.TryAskAsync(token => gitHub.RunsAsync(workflow, head, token), stopBy, CancellationToken.None);
        if (!listed)
        {
            await calls.SayAsync($"the {name} runs could not be listed; cancel PR #{number}'s unfinished runs by hand");
            return;
        }

        foreach (var id in runs!.Where(run => run.Status != "completed").Select(run => run.DatabaseId).Where(asked.Add))
        {
            var (cancelled, _) = await calls.TryAskAsync(
                token => GitHubCalls.AnsweredAsync(() => gitHub.CancelRunAsync(id, token)), stopBy, CancellationToken.None);
            await calls.SayAsync(cancelled ? $"cancelled {name} run {id}" : $"{name} run {id} could not be cancelled");
        }
    }
}
