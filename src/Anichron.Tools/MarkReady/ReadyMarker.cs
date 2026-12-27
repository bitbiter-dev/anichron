using static Anichron.Tools.LabelScripts;

namespace Anichron.Tools.MarkReady;

/// <summary>Moves an issue to <see cref="Ready"/> for <c>scripts/mark-ready.sh</c>, whose header gives the exit codes.</summary>
/// <remarks>
/// <list type="number">
/// <item>Asks <c>scripts/issue-readiness.sh</c> of the issue as if it were ready, and stops before any label changes
/// on a missing part, or on a release label the repository does not have.</item>
/// <item>Swaps the issue's state labels (<c>scripts/state-labels.sh</c>) for <see cref="Ready"/>, adding a release
/// label if one is given. An issue already ready has the label taken off first, so the bot checks it again,
/// and put back when that or the swap fails.</item>
/// <item>Waits for the new label event, then until every bot run on the issue since it has finished and one of them
/// checked it, neither skipped nor cancelled (<see cref="Deadline"/>). A run that did not succeed stops it; otherwise it ends ready only
/// if the issue still carries <see cref="Ready"/>, and prints the bot's last comment if not.</item>
/// </list>
/// </remarks>
/// <param name="issues">The issue on GitHub.</param>
/// <param name="scripts">The label scripts.</param>
/// <param name="clock">Every clock read and wait.</param>
/// <param name="settings">The waits.</param>
/// <param name="output">Where the outcome goes.</param>
/// <param name="say">Where its progress goes.</param>
internal sealed class ReadyMarker(IIssues issues, ILabelScripts scripts, TimeProvider clock, MarkReadySettings settings, TextWriter output, TextWriter say)
{
    internal const string Bot = "github-actions";

    /// <summary>Marks <paramref name="number"/> ready, and returns 0 once the bot has kept it so.</summary>
    /// <param name="number">The issue.</param>
    /// <param name="release">A release label to add, or <c>null</c>.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A part or the release label is missing, a bot run failed, the bot moved the issue back, or a wait timed out.</exception>
    public async Task<int> MarkAsync(int number, string? release, CancellationToken ct)
    {
        var issue = await issues.ViewAsync(number, ct);
        var labels = issue.Labels;
        var missing = await scripts.MissingPartsAsync(issue.Text() with { Labels = [.. labels, Ready] }, ct);
        if (missing.Count > 0)
            throw new ToolStopException($"#{number} is missing parts, so no label changed:\n{string.Join('\n', missing.Select(part => $"- {part}"))}");

        if (release is not null && !await issues.LabelExistsAsync(release, ct))
            throw new ToolStopException($"the repository has no label {release}, so no label of #{number} changed");

        var states = await scripts.StateLabelsAsync(ct);
        var seen = (await issues.LabelledAsync(number, Ready, ct)).Count;
        IReadOnlyList<string> added = release is null ? [Ready] : [Ready, release];
        IReadOnlyList<string> removed = [.. labels.Where(label => label != Ready && states.Contains(label))];
        if (labels.Contains(Ready))
            await RelabelAsync(number, added, removed, ct);
        else
            await issues.EditLabelsAsync(number, added, removed, ct);
        await say.WriteLineAsync($"#{number} labelled {Ready}; waiting for the Issue readiness run".AsMemory(), ct);

        var deadline = new Deadline(clock, settings.Poll, settings.Timeout);
        var since = await deadline.PollAsync(
            async () =>
            {
                var labelled = await issues.LabelledAsync(number, Ready, ct);
                return labelled.Count > seen ? Polled.Ended<DateTimeOffset?>(labelled[^1]) : Polled.Pending<DateTimeOffset?>();
            },
            () => Task.FromResult<DateTimeOffset?>(null),
            ct) ?? throw new ToolStopException($"#{number}'s {Ready} label event never appeared; check the issue before reporting it ready");
        var checks = await deadline.PollAsync(
            async () =>
            {
                var runs = (await issues.ReadinessRunsAsync(since, ct)).Where(run => run.DisplayTitle == issue.Title).ToList();
                var ran = runs.Where(run => run.Conclusion is not ("skipped" or "cancelled")).ToList();
                return ran.Count > 0 && runs.All(run => run.Status == "completed") ? Polled.Ended<IReadOnlyList<ReadinessRun>?>(ran) : Polled.Pending<IReadOnlyList<ReadinessRun>?>();
            },
            () => Task.FromResult<IReadOnlyList<ReadinessRun>?>(null),
            ct) ?? throw new ToolStopException($"no Issue readiness run on #{number} finished; check the issue before reporting it ready");
        if (checks.FirstOrDefault(run => run.Conclusion != "success") is { } failed)
            throw new ToolStopException($"an Issue readiness run on #{number} ended {failed.Conclusion}; check the issue before reporting it ready");

        var after = await issues.ViewAsync(number, ct);
        if (!after.Labels.Contains(Ready))
        {
            var comment = after.Comments.LastOrDefault(comment => comment.Author == Bot)?.Body;
            throw new ToolStopException($"the bot moved #{number} back; add what it lacks and run scripts/mark-ready.sh again:\n{comment}");
        }

        await output.WriteLineAsync($"#{number} is {Ready}".AsMemory(), ct);
        return 0;
    }

    /// <summary>Takes <see cref="Ready"/> off and edits the labels, and puts it back when either edit fails or is stopped.</summary>
    /// <param name="number">The issue.</param>
    /// <param name="added">The labels added, <see cref="Ready"/> among them.</param>
    /// <param name="removed">The labels removed.</param>
    /// <param name="ct">A signal.</param>
    private async Task RelabelAsync(int number, IReadOnlyList<string> added, IReadOnlyList<string> removed, CancellationToken ct)
    {
        try
        {
            await issues.EditLabelsAsync(number, [], [Ready], ct);
            await issues.EditLabelsAsync(number, added, removed, ct);
        }
        catch (Exception failed)
        {
            await PutBackAsync(number, failed);
            throw;
        }
    }

    private async Task PutBackAsync(int number, Exception failed)
    {
        try
        {
            await issues.EditLabelsAsync(number, [Ready], [], CancellationToken.None);
        }
        catch (GitHubException e)
        {
            throw new ToolStopException($"{failed.Message}\n#{number} may have lost {Ready}, and putting it back failed too, so add it by hand: {e.Message}");
        }
    }
}
