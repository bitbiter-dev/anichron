using Anichron.Tools.Terminal;

namespace Anichron.Tools.Releasing;

/// <summary>
/// What must hold before a release's tag. What is read from GitHub, git and the registry is read on every call; a
/// question the release's record answers is not asked again.
/// </summary>
/// <param name="prompts">What it asks.</param>
/// <param name="seams">What it reads.</param>
internal sealed class Prerequisites(Prompts prompts, ReleaseSeams seams)
{
    /// <summary>Checks them all, and returns the images to look at.</summary>
    /// <param name="release">The release, which keeps each answer.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">One that can't be overridden doesn't hold.</exception>
    /// <exception cref="QuitException">The maintainer gave no reason to go on.</exception>
    public async Task<PublishedImages> CheckAsync(ReleaseIssue release, CancellationToken ct)
    {
        await prompts.SayAsync("Checking the prerequisites:\n");
        var images = await BlockingAsync(release, ct);
        var version = release.Record.Version();
        if (version.GateLabel is { } label)
            await GateAsync(release, label, ct);
        if (version.IsFirstStable && !release.Record.PromiseKept)
            await PromiseAsync(release, ct);
        await FloorAsync(release, ct);
        await release.KeepAsync(release.Record with { Checked = seams.Clock.GetUtcNow() }, ct);
        return images;
    }

    private async Task<PublishedImages> BlockingAsync(ReleaseIssue release, CancellationToken ct)
    {
        var (tag, commit) = (release.Record.Tag, release.Record.Commit);
        var problems = new List<string>();
        if (!await seams.Git.IsOnMasterAsync(commit, ct))
            problems.Add($"{commit} is not on master");
        if (await seams.GitHub.GateAsync(commit, ct) is not { Conclusion: "success" })
            problems.Add($"CI gate has not passed on {commit}");
        if (await seams.GitHub.ReleaseAsync(tag, ct) is { } taken)
            problems.Add($"{tag} already has a release, without a tag: {taken.Url}");
        var answer = await seams.Scripts.ImagesAsync(commit, release.Record.Version().Images, ct);
        if (answer.Images is null)
            problems.Add(answer.Problem);
        if (problems.Count > 0 || answer.Images is not { } images)
        {
            await prompts.SayAsync(string.Concat(problems.Select(problem => $"  - {problem}\n")));
            throw new ToolStopException($"{tag} can't be released yet (above): run this again once that is solved, or close {release.Url} to give it up");
        }

        await prompts.SayAsync("  on master, CI gate passed, images published, version free\n");
        return images;
    }

    private async Task GateAsync(ReleaseIssue release, string label, CancellationToken ct)
    {
        var open = await seams.GitHub.OpenIssuesAsync(label, ct);
        if (open.Count == 0)
        {
            await prompts.SayAsync($"  no open {label} issue\n");
            return;
        }

        await prompts.SayAsync($"  open {label} issues:\n{string.Concat(open.Select(issue => $"    #{issue.Number} {issue.Title}\n"))}");
        if (release.Record.Gate is null)
            await release.KeepAsync(release.Record with { Gate = new GateOverride(open, await ReasonAsync(ct)) }, ct);
    }

    private async Task PromiseAsync(ReleaseIssue release, CancellationToken ct)
    {
        await ConfirmAsync("Did every beta upgrade keep ADR 0022's data promise? ", ct);
        await ConfirmAsync("Is no data-loss or privacy bug open? ", ct);
        await release.KeepAsync(release.Record with { PromiseKept = true }, ct);
    }

    private async Task ConfirmAsync(string question, CancellationToken ct)
    {
        if ((await prompts.ChooseAsync(question, [new Choice('y', "yes"), new Choice('n', "no"), Choice.Stop], ct)).Key == 'n')
            throw new ToolStopException("v1.0.0 has to wait for that");
    }

    private async Task FloorAsync(ReleaseIssue release, CancellationToken ct)
    {
        var report = (await seams.Scripts.FloorAsync(ct)).FirstOrDefault(report => report.Commit == release.Record.Commit);
        if (report is { Passed: true })
        {
            await prompts.SayAsync("  every blocking check passed on the floor simulator\n");
            return;
        }

        await prompts.SayAsync($"  floor simulator: {ReleaseRecord.Describe(report)}\n");
        if (release.Record.Floor is null)
            await release.KeepAsync(release.Record with { Floor = new FloorOverride(report, await ReasonAsync(ct)) }, ct);
    }

    private async Task<string> ReasonAsync(CancellationToken ct)
    {
        var reason = (await prompts.AskAsync("Why release anyway? It is public, in the release's issue. Nothing stops here:", ct)).Trim();
        return reason.Length > 0 ? reason : throw new QuitException();
    }
}
