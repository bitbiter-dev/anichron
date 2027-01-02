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
        await prompts.SayAsync($"Checking whether {release.Record.Tag} can be released:\n");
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
            problems.Add("the commit is not on master");
        if (await seams.GitHub.GateAsync(commit, ct) is not { Conclusion: "success" })
            problems.Add("CI has not passed on the commit");
        if (await seams.GitHub.ReleaseAsync(tag, ct) is { } taken)
            problems.Add($"GitHub already has a release {tag}, though its tag doesn't exist: {taken.Url}");
        var answer = await seams.Scripts.ImagesAsync(commit, release.Record.Version().Images, ct);
        if (answer.Images is null)
            problems.Add(answer.Problem);
        var open = release.Record.Version().IsFirstBeta ? await seams.Scripts.OpenChecksAsync(commit, ct) : null;
        if (open is not null)
            problems.Add("not every blocking hands-on check has passed on every device (below)");
        if (problems.Count > 0 || answer.Images is not { } images)
        {
            await prompts.SayAsync(string.Concat(problems.Select(problem => $"  - {seams.Ink.Error(problem)}\n")) + (open is null ? "" : $"\n{open}\n"));
            throw new ToolStopException($"{tag} can't be released yet (above). Solve that and run this again, or close {release.Url} to give it up");
        }

        await prompts.SayAsync("  the commit is on master, CI passed, its images are published and the version is free\n");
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

        await prompts.SayAsync($"  {seams.Ink.Warning($"{label} issues are still open:")}\n{string.Concat(open.Select(issue => $"    #{issue.Number} {issue.Title}\n"))}");
        if (release.Record.Gate is null)
            await release.KeepAsync(release.Record with { Gate = new GateOverride(open, await ReasonAsync(ct)) }, ct);
    }

    private async Task PromiseAsync(ReleaseIssue release, CancellationToken ct)
    {
        await ConfirmAsync("Did every upgrade from a beta keep what people made, as promised? ", ct);
        await ConfirmAsync("Are all data-loss and privacy bugs fixed? ", ct);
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
            await prompts.SayAsync("  every blocking hands-on check passed on the floor simulator\n");
            return;
        }

        var missing = report is null
            ? "nobody has finished the hands-on checks for this commit on the floor simulator (scripts/hands-on.sh)"
            : $"hands-on checks on the floor simulator: {ReleaseRecord.Describe(report)}";
        await prompts.SayAsync($"  {seams.Ink.Warning(missing)}\n");
        if (release.Record.Floor is null)
            await release.KeepAsync(release.Record with { Floor = new FloorOverride(report, await ReasonAsync(ct)) }, ct);
    }

    private async Task<string> ReasonAsync(CancellationToken ct)
    {
        var reason = (await prompts.AskAsync("Your answer is public, in the release's issue. Enter alone stops.\nWhy release anyway?", ct)).Trim();
        return reason.Length > 0 ? reason : throw new QuitException();
    }
}
