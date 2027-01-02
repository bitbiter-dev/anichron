using Anichron.Tools.Terminal;

namespace Anichron.Tools.Releasing;

/// <summary>What a release runs against.</summary>
/// <param name="Keys">The maintainer's keys and lines.</param>
/// <param name="Output">What the maintainer reads.</param>
/// <param name="Git">The checkout.</param>
/// <param name="GitHub">The repository.</param>
/// <param name="Scripts">The repository's scripts.</param>
/// <param name="Clock">Every timestamp and wait.</param>
/// <param name="Ink">Colours errors and warnings.</param>
internal sealed record ReleaseSeams(
    IKeys Keys, TextWriter Output, IReleaseGit Git, IReleaseGitHub GitHub, IReleaseScripts Scripts, TimeProvider Clock, Ink Ink);

/// <summary>
/// Takes one release from its version to its publication, or goes on with the interrupted one: the release whose issue is
/// open. Which step comes next is read from GitHub; the issue holds only the maintainer's answers.
/// </summary>
internal sealed class Wizard
{
    private const int offered = 10;
    private const int searched = 200;

    private readonly ReleaseSeams seams;
    private readonly Prompts prompts;
    private readonly SignedTag signedTag;
    private readonly Publication publication;

    private Wizard(string home, ReleaseSeams seams)
    {
        this.seams = seams;
        prompts = new Prompts(seams.Keys, seams.Output, TimeSpan.FromSeconds(1));
        signedTag = new SignedTag(prompts, seams, home);
        publication = new Publication(prompts, seams);
    }

    /// <summary>Runs until the release is published or the maintainer stops; returns the exit code.</summary>
    /// <param name="home">The maintainer's home folder, whose <c>.ssh</c> holds the keys that sign it.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">The release can't go on.</exception>
    public static async Task<int> RunAsync(string home, ReleaseSeams seams, CancellationToken ct)
    {
        var wizard = new Wizard(home, seams);
        try
        {
            await wizard.WalkAsync(ct);
        }
        catch (QuitException)
        {
            await wizard.prompts.SayAsync("\nStopped. Run scripts/release-wizard.sh again to go on from here.\n");
        }

        return 0;
    }

    private async Task WalkAsync(CancellationToken ct)
    {
        if (!(await seams.GitHub.RulesetsAsync(ct)).Any(ruleset => ruleset.ProtectsReleases))
            throw new ToolStopException("GitHub doesn't protect the release tags: no active ruleset lets only the repository's admins create, move and delete v* tags");
        var records = await seams.GitHub.OpenRecordsAsync(ct);
        if (records.Count > 1)
            throw new ToolStopException($"more than one release is open; close all but one: {string.Join(' ', records.Select(record => record.Url))}");
        if (!await seams.Keys.LendAsync(() => seams.Git.FetchMasterAsync(ct)))
            throw new ToolStopException("cannot fetch master");
        var tags = await seams.Keys.LendAsync(() => seams.Git.TagsAsync(ct));
        var release = records.Count == 0 ? await StartAsync(tags, ct) : await ResumeAsync(records[0]);

        if (!tags.TryGetValue(release.Record.Tag, out var tagged))
            await TagAsync(release, ct);
        else if (tagged != release.Record.Commit)
            throw new ToolStopException($"{release.Record.Tag} is on {tagged}, but {release.Url} is for {release.Record.Commit}");

        var view = await publication.ReleaseAsync(release.Record, ct);
        if (view.IsDraft)
            await publication.PublishAsync(release, view, ct);
        await release.CloseAsync(completed: true, ct);
        await prompts.SayAsync($"{release.Record.Tag} is released, and its issue is closed.\n");
    }

    private async Task<ReleaseIssue> ResumeAsync(RecordIssue issue)
    {
        var record = ReleaseRecord.Parse(issue.Body)
            ?? throw new ToolStopException($"cannot read the release in {issue.Url}: close it to start anew");
        await prompts.SayAsync($"Going on with {record.Tag} on {record.CommitLabel()}: {issue.Url}\n");
        return new ReleaseIssue(seams.GitHub, issue.Number, issue.Url, record);
    }

    private async Task<ReleaseIssue> StartAsync(IReadOnlyDictionary<string, string> tags, CancellationToken ct)
    {
        var (version, _) = await prompts.PickAsync(
            "Which version?", ReleaseVersion.Next(tags.Keys), option => $"{option.Version.Tag}  {option.Meaning}", ct);
        var commit = await CommitAsync(ct);
        var record = new ReleaseRecord(version.Tag, commit.Sha, commit.Subject);
        var issue = await seams.GitHub.OpenRecordAsync($"Release {version.Tag}", record.Render(), ct);
        await prompts.SayAsync($"Your answers are kept in the release's issue: {issue.Url}\n");
        return new ReleaseIssue(seams.GitHub, issue.Number, issue.Url, record);
    }

    private async Task<ListedCommit> CommitAsync(CancellationToken ct)
    {
        await prompts.SayAsync("Looking up which commits can be released.\n");
        var passed = (await seams.Scripts.FloorAsync(ct)).Where(report => report.Passed).Select(report => report.Commit).ToHashSet(StringComparer.Ordinal);
        var commits = (await seams.Git.MasterCommitsAsync(searched, ct)).Where((commit, i) => i < offered || passed.Contains(commit.Sha)).ToList();
        var images = await Task.WhenAll(commits.Select(commit => seams.Scripts.ImagesAsync(commit.Sha, null, ct)));
        var published = commits.Where((_, i) => images[i].Images is not null).ToList();
        if (published.Count == 0)
            throw new ToolStopException($"none of master's last commits has its images published: {images.FirstOrDefault()?.Problem}");
        if (published.Count < commits.Count)
            await LeftOutAsync("their images can't be released", commits.Zip(images).Where(pair => pair.Second.Images is null).Select(pair => $"{pair.First.Short} {pair.First.Subject}: {pair.Second.Problem}"));
        var keys = await Task.WhenAll(published.Select(commit => signedTag.KeysAsync(commit.Sha, ct)));
        var signable = published.Where((_, i) => keys[i].Count > 0).ToList();
        if (signable.Count == 0)
            throw new ToolStopException($"this machine can sign none of master's last commits: {signedTag.NoKey}");
        if (signable.Count < published.Count)
            await LeftOutAsync($"this machine can't sign them ({signedTag.NoKey})", published.Except(signable).Select(commit => $"{commit.Short} {commit.Subject}"));
        return await prompts.PickAsync(
            "Which commit?",
            signable,
            signable.FindIndex(commit => passed.Contains(commit.Sha)),
            commit => $"{commit.Short} {ReleaseRecord.Title(commit.Subject)}{(passed.Contains(commit.Sha) ? "  (passed on the floor simulator)" : "")}",
            ct);
    }

    private Task LeftOutAsync(string reason, IEnumerable<string> commits)
        => prompts.SayAsync($"Left out, as {reason}:\n{string.Concat(commits.Select(commit => $"  - {commit}\n"))}");

    private async Task TagAsync(ReleaseIssue release, CancellationToken ct)
    {
        if (release.Record.Stack is { Problem: not null })
            await FailAsync(release, ct);
        var keys = await signedTag.KeysAsync(release.Record.Commit, ct);
        if (keys.Count == 0)
            throw new ToolStopException($"this machine has none of the keys that may sign this commit: {signedTag.NoKey}. Close {release.Url} to give the release up");
        var images = await new Prerequisites(prompts, seams).CheckAsync(release, ct);
        if (release.Record.Scenarios?.Digests != images.Digests)
            await ScenariosAsync(release, images, ct);
        if (release.Record.Stack?.Digests != images.Digests)
        {
            if (release.Record.Stack is not null)
                await prompts.SayAsync($"The images at {images.Tag} are no longer the ones you looked at, so look again.\n");
            await release.KeepAsync(release.Record with { Stack = await new StackCheck(prompts, seams).RunAsync(images, ct) }, ct);
            if (release.Record.Stack is { Problem: not null })
                await FailAsync(release, ct);
        }

        if (await seams.GitHub.RunAsync(release.Record.Tag, ct) is { } earlier)
            await release.KeepAsync(release.Record with { EarlierRun = earlier.DatabaseId }, ct);
        await signedTag.PushAsync(release.Record, keys, ct);
    }

    private async Task ScenariosAsync(ReleaseIssue release, PublishedImages images, CancellationToken ct)
    {
        await prompts.SayAsync($"Running the testbed's scenarios on the images {images.Tag}. This takes a few minutes.\n");
        if (!await seams.Scripts.CheckScenariosAsync(images, ct))
            throw new ToolStopException($"the testbed's scenarios didn't pass on the images {images.Tag} (above). Solve that and run this again, or close {release.Url} to give the release up");
        await release.KeepAsync(release.Record with { Scenarios = new ScenarioPass(seams.Clock.GetUtcNow(), images.Digests) }, ct);
    }

    private static async Task FailAsync(ReleaseIssue release, CancellationToken ct)
    {
        await release.CloseAsync(completed: false, ct);
        throw new ToolStopException($"the test site didn't pass, so {release.Url} is closed. The next run starts a new release");
    }
}
