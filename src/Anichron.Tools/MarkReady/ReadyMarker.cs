using static Anichron.Tools.LabelScripts;

namespace Anichron.Tools.MarkReady;

/// <summary>Moves an issue to <see cref="Ready"/> for <c>scripts/mark-ready.sh</c>, whose header gives the exit codes.</summary>
/// <remarks>
/// <list type="number">
/// <item>Asks <c>scripts/issue-readiness.sh</c> of the issue as if it were ready, and stops before any label changes
/// on a missing part.</item>
/// <item>Swaps the issue's state labels (<c>scripts/state-labels.sh</c>) for <see cref="Ready"/>, adding a release
/// label if one is given. An issue already ready has the label taken off first, so the bot checks it again.</item>
/// <item>Waits for the new label event, then until every bot run on the issue since it has finished and one of them
/// checked it, not skipped (<see cref="Deadline"/>). A run that did not succeed stops it; otherwise it ends ready only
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
    /// <exception cref="ToolStopException">A part is missing, a bot run failed, the bot moved the issue back, or a wait timed out.</exception>
    public async Task<int> MarkAsync(int number, string? release, CancellationToken ct)
    {
        var issue = await issues.ViewAsync(number, ct);
        var labels = issue.Labels;
        var missing = await scripts.MissingPartsAsync(issue.Text() with { Labels = [.. labels, Ready] }, ct);
        if (missing.Count > 0)
            throw new ToolStopException($"#{number} is missing parts, so no label changed:\n{string.Join('\n', missing.Select(part => $"- {part}"))}");

        var states = await scripts.StateLabelsAsync(ct);
        var seen = (await issues.LabelledAsync(number, Ready, ct)).Count;
        if (labels.Contains(Ready))
            await issues.EditLabelsAsync(number, [], [Ready], ct);
        await issues.EditLabelsAsync(number, release is null ? [Ready] : [Ready, release], [.. labels.Where(label => label != Ready && states.Contains(label))], ct);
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
                var ran = runs.Where(run => run.Conclusion != "skipped").ToList();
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
            throw new ToolStopException($"the bot moved #{number} back; fix the body and run scripts/mark-ready.sh again:\n{comment}");
        }

        await output.WriteLineAsync($"#{number} is {Ready}".AsMemory(), ct);
        return 0;
    }
}
