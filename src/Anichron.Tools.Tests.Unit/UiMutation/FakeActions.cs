using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

/// <summary>GitHub Actions' artifacts and runs, in memory. A listing not set answers empty; one set to fail throws.</summary>
internal sealed class FakeActions : IActions
{
    private long nextId = 1;

    /// <summary>The repository's artifacts, by name, newest first.</summary>
    public Dictionary<string, List<Artifact>> Listed { get; } = [];

    public HashSet<string> FailingListings { get; } = [];

    /// <summary>Each run's artifacts, by run and name.</summary>
    public Dictionary<(long Run, string Name), List<Artifact>> RunListed { get; } = [];

    public HashSet<long> FailingRunListings { get; } = [];

    public Dictionary<long, DateTimeOffset?> Started { get; } = [];

    /// <summary>The weekly workflow's runs, newest first; <c>null</c> to fail.</summary>
    public List<long>? WeeklyRuns { get; set; } = [];

    /// <summary>What each artifact's zip holds: the report, its commit and its setup; absent when it cannot be fetched.</summary>
    public Dictionary<long, (string Report, string? Commit, string? Setup)> Contents { get; } = [];

    /// <summary>Artifacts that download but hold no report.</summary>
    public HashSet<long> Empty { get; } = [];

    public List<long> Downloads { get; } = [];

    public List<string> DownloadedInto { get; } = [];

    public Artifact Master(string sha, string? report, string? setup = null, string branch = "master")
    {
        var artifact = Add(ArtifactNames.Incremental, new ArtifactRun(nextId + 1000, branch, sha), null);
        if (report is not null)
            Contents[artifact.Id] = (report, null, setup);
        return artifact;
    }

    public Artifact Red(string sha, string? report, string branch = "master")
    {
        var artifact = Add(ArtifactNames.Red, new ArtifactRun(nextId + 1000, branch, sha), null);
        if (report is not null)
            Contents[artifact.Id] = (report, null, null);
        return artifact;
    }

    public Artifact PullRequestRun(
        int pr, long run, DateTimeOffset created, DateTimeOffset? started, string? report, string? commit, string? setup)
    {
        var artifact = Add(ArtifactNames.Run(pr), new ArtifactRun(run, "topic", "feedface"), created);
        Started[run] = started;
        if (report is not null)
            Contents[artifact.Id] = (report, commit, setup);
        return artifact;
    }

    public Artifact Add(string name, ArtifactRun run, DateTimeOffset? created, bool expired = false)
    {
        var artifact = new Artifact(nextId++, name, expired, created, run);
        Listed.TryAdd(name, []);
        Listed[name].Add(artifact);
        return artifact;
    }

    public Task<IReadOnlyList<Artifact>> ArtifactsAsync(string name, CancellationToken ct)
        => FailingListings.Contains(name)
            ? throw new GitHubException("api actions", $"cannot list {name}", unreachable: false)
            : Task.FromResult<IReadOnlyList<Artifact>>(Listed.GetValueOrDefault(name, []));

    public Task<IReadOnlyList<Artifact>> RunArtifactsAsync(long run, string name, CancellationToken ct)
        => FailingRunListings.Contains(run)
            ? throw new GitHubException("api actions", $"cannot list run {run}", unreachable: false)
            : Task.FromResult<IReadOnlyList<Artifact>>(RunListed.GetValueOrDefault((run, name), []));

    public Task<DateTimeOffset?> RunStartedAsync(long run, CancellationToken ct)
        => Started.TryGetValue(run, out var started) ? Task.FromResult(started) : throw new GitHubException("api actions", $"no run {run}", unreachable: false);

    public Task<IReadOnlyList<long>> WorkflowRunsAsync(string workflow, CancellationToken ct)
    {
        workflow.Should().Be(Seeder.WeeklyWorkflow);
        return WeeklyRuns is { } runs ? Task.FromResult<IReadOnlyList<long>>(runs) : throw new GitHubException("api actions", "cannot list the weekly runs", unreachable: false);
    }

    public async Task<bool> DownloadAsync(Artifact artifact, string directory, CancellationToken ct)
    {
        Downloads.Add(artifact.Id);
        DownloadedInto.Add(directory);
        Directory.EnumerateFileSystemEntries(directory).Should().BeEmpty();
        if (Empty.Contains(artifact.Id))
            return true;
        if (!Contents.TryGetValue(artifact.Id, out var contents))
            return false;
        var files = new BaselineFiles(directory);
        await File.WriteAllTextAsync(files.Report, contents.Report, ct);
        if (contents.Commit is not null)
            await File.WriteAllTextAsync(files.CommitFile, $"{contents.Commit}\n", ct);
        if (contents.Setup is not null)
            await File.WriteAllTextAsync(files.SetupFile, $"{contents.Setup}\n", ct);
        return true;
    }
}
