using Anichron.Tools.Terminal;

namespace Anichron.Tools.Releasing;

/// <summary>What a release runs against.</summary>
/// <param name="Keys">The maintainer's keys and lines.</param>
/// <param name="Output">What the maintainer reads.</param>
/// <param name="Git">The checkout.</param>
/// <param name="GitHub">The repository.</param>
/// <param name="Scripts">The repository's scripts.</param>
/// <param name="Clock">Every timestamp and wait.</param>
internal sealed record ReleaseSeams(IKeys Keys, TextWriter Output, IReleaseGit Git, IReleaseGitHub GitHub, IReleaseScripts Scripts, TimeProvider Clock);

/// <summary>Where a release finds the keys that sign it.</summary>
/// <param name="Signers"><c>.github/release-signers</c>.</param>
/// <param name="SshFolder">The maintainer's <c>~/.ssh</c>.</param>
internal sealed record ReleaseSettings(string Signers, string SshFolder);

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

    private Wizard(ReleaseSettings settings, ReleaseSeams seams)
    {
        this.seams = seams;
        prompts = new Prompts(seams.Keys, seams.Output, TimeSpan.FromSeconds(1));
        signedTag = new SignedTag(prompts, seams, settings);
        publication = new Publication(prompts, seams);
    }

    /// <summary>Runs until the release is published or the maintainer stops; returns the exit code.</summary>
    /// <param name="settings">Where the keys are.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">The release can't go on.</exception>
    public static async Task<int> RunAsync(ReleaseSettings settings, ReleaseSeams seams, CancellationToken ct)
    {
        var wizard = new Wizard(settings, seams);
        try
        {
            await wizard.WalkAsync(ct);
        }
        catch (QuitException)
        {
            await wizard.prompts.SayAsync("\nStopped. scripts/release-wizard.sh goes on from here.\n");
        }

        return 0;
    }

    private async Task WalkAsync(CancellationToken ct)
    {
        if (!(await seams.GitHub.RulesetsAsync(ct)).Any(ruleset => ruleset.ProtectsReleases))
            throw new ToolStopException("no active ruleset lets only the repository's admins create, move and delete v* tags (ADR 0030)");
        var records = await seams.GitHub.OpenRecordsAsync(ct);
        if (records.Count > 1)
            throw new ToolStopException($"more than one release is open; close all but one: {string.Join(' ', records.Select(record => record.Url))}");
        if (!await seams.Git.FetchMasterAsync(ct))
            throw new ToolStopException("cannot fetch master");
        var tags = await seams.Git.TagsAsync(ct);
        var release = records.Count == 0 ? await StartAsync(tags, ct) : await ResumeAsync(records[0]);

        long? earlier = null;
        if (!tags.TryGetValue(release.Record.Tag, out var tagged))
            earlier = await TagAsync(release, ct);
        else if (tagged != release.Record.Commit)
            throw new ToolStopException($"{release.Record.Tag} is on {tagged}, but {release.Url} is for {release.Record.Commit}");

        var view = await publication.ReleaseAsync(release.Record.Tag, earlier, ct);
        if (view.IsDraft)
            await publication.PublishAsync(release, view, ct);
        await release.CloseAsync(completed: true, ct);
        await prompts.SayAsync($"{release.Record.Tag} is released, and {release.Url} is closed.\n");
    }

    private async Task<ReleaseIssue> ResumeAsync(RecordIssue issue)
    {
        var record = ReleaseRecord.Parse(issue.Body)
            ?? throw new ToolStopException($"cannot read the release in {issue.Url}: close it to start anew");
        await prompts.SayAsync($"Going on with {record.Tag} on {record.Commit} {record.Subject}: {issue.Url}\n");
        return new ReleaseIssue(seams.GitHub, issue.Number, issue.Url, record);
    }

    private async Task<ReleaseIssue> StartAsync(IReadOnlyDictionary<string, string> tags, CancellationToken ct)
    {
        var (version, _) = await prompts.PickAsync(
            "Which version?", ReleaseVersion.Next(tags.Keys), option => $"{option.Version.Tag}  {option.Meaning}", ct);
        var commit = await CommitAsync(ct);
        var record = new ReleaseRecord(version.Tag, commit.Sha, commit.Subject);
        var issue = await seams.GitHub.OpenRecordAsync($"Release {version.Tag}", record.Render(), ct);
        await prompts.SayAsync($"{issue.Url} keeps this release's answers.\n");
        return new ReleaseIssue(seams.GitHub, issue.Number, issue.Url, record);
    }

    private async Task<ListedCommit> CommitAsync(CancellationToken ct)
    {
        await prompts.SayAsync("Reading master's commits, their images and their reports.\n");
        var passed = (await seams.Scripts.FloorAsync(ct)).Where(report => report.Passed).Select(report => report.Commit).ToHashSet(StringComparer.Ordinal);
        var commits = (await seams.Git.MasterCommitsAsync(searched, ct)).Where((commit, i) => i < offered || passed.Contains(commit.Sha)).ToList();
        var images = await Task.WhenAll(commits.Select(commit => seams.Scripts.ImagesAsync(commit.Sha, null, ct)));
        var published = commits.Where((_, i) => images[i].Tag is not null).ToList();
        if (published.Count == 0)
            throw new ToolStopException($"none of master's last commits has its images published: {images.FirstOrDefault()?.Problem}");
        return await prompts.PickAsync(
            "Which commit?",
            published,
            published.FindIndex(commit => passed.Contains(commit.Sha)),
            commit => $"{commit.Short} {commit.Subject}{(passed.Contains(commit.Sha) ? "  (passed on the floor simulator)" : "")}",
            ct);
    }

    /// <summary>Everything before the tag, then the tag; returns the workflow run an earlier tag of that name left.</summary>
    /// <param name="release">The release.</param>
    /// <param name="ct">A signal.</param>
    private async Task<long?> TagAsync(ReleaseIssue release, CancellationToken ct)
    {
        if (release.Record.Stack is { Problem: not null })
            await FailAsync(release, ct);
        var keys = await signedTag.KeysAsync(ct);
        var imageTag = await new Prerequisites(prompts, seams).CheckAsync(release, ct);
        if (release.Record.Stack is null)
        {
            await release.KeepAsync(release.Record with { Stack = await new StackCheck(prompts, seams).RunAsync(imageTag, ct) }, ct);
            if (release.Record.Stack is { Problem: not null })
                await FailAsync(release, ct);
        }

        var earlier = await seams.GitHub.RunAsync(release.Record.Tag, ct);
        await signedTag.PushAsync(release.Record, keys, ct);
        return earlier?.DatabaseId;
    }

    private static async Task FailAsync(ReleaseIssue release, CancellationToken ct)
    {
        await release.CloseAsync(completed: false, ct);
        throw new ToolStopException($"the stack check failed, so {release.Url} is closed; the next run starts a new release");
    }
}
