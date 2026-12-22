namespace Anichron.Tools.UiMutation;

/// <summary>Where a seeded baseline came from, and why when a pull request's run was passed over.</summary>
internal enum SeedSource
{
    /// <summary>The pull request's own newest run.</summary>
    PullRequest = 0,

    /// <summary>Master's, with no pull request asked for or no run of it.</summary>
    Master = 1,

    /// <summary>Master's: the pull request's run started before the newest weekly full run's baseline.</summary>
    Weekly = 2,

    /// <summary>Master's: the pull request's run was measured under another setup.</summary>
    Setup = 3,

    /// <summary>Master's: the pull request's run cannot be checked or fetched.</summary>
    Unchecked = 4,
}

/// <summary>A seeded baseline: where from, and the commit it was measured on (<c>null</c> when this checkout lacks it).</summary>
/// <param name="Source">Where from.</param>
/// <param name="Commit">The commit.</param>
internal sealed record Seed(SeedSource Source, string? Commit);

/// <summary>Seeds the UI's incremental baseline from GitHub into <paramref name="paths"/>' reports.</summary>
/// <param name="repository">The checkout.</param>
/// <param name="actions">GitHub Actions.</param>
/// <param name="setup">The measurement setup a pull request's run must match.</param>
/// <param name="paths">Where the baseline lands.</param>
/// <param name="ct">Stops its git calls.</param>
internal sealed class Seeder(IRepository repository, IActions actions, MeasurementSetup setup, UiPaths paths, CancellationToken ct)
{
    public const string WeeklyWorkflow = "mutation-divergence.yml";

    private BaselineFiles Reports => new(paths.Reports);

    /// <summary>
    /// Seeds from pull request <paramref name="pr"/>'s newest run when it is usable, else from master's
    /// <see cref="ArtifactNames.Incremental"/> artifact whose commit is the newest ancestor of HEAD; <c>null</c> when neither.
    /// </summary>
    /// <param name="pr">The pull request, or <c>null</c> for master's only.</param>
    public async Task<Seed?> SeedAsync(int? pr)
    {
        var source = SeedSource.Master;
        if (pr is { } number)
        {
            var (seed, passedOver) = await FromPullRequestAsync(number);
            if (seed is not null)
                return seed;
            source = passedOver;
        }

        var commit = await FromMasterAsync();
        return commit is null ? null : new Seed(source, commit);
    }

    /// <summary>Seeds from master's newest ancestor of HEAD; its commit, or <c>null</c> when there is none to fetch.</summary>
    public async Task<string?> FromMasterAsync()
    {
        Artifact? best = null;
        var bestDepth = -1;
        foreach (var artifact in await ListAsync(ArtifactNames.Incremental))
        {
            var sha = artifact.WorkflowRun is { HeadBranch: "master" } run ? run.HeadSha : null;
            if (sha is null || !await repository.IsAncestorOfHeadAsync(sha, ct))
                continue;
            var depth = await repository.DepthAsync(sha, ct);
            if (depth > bestDepth)
                (best, bestDepth) = (artifact, depth);
        }

        if (best is null)
            return null;
        using var fetched = await FetchAsync(best);
        if (fetched is null)
            return null;
        var commit = best.WorkflowRun!.HeadSha!;
        Reports.Place(fetched.Files, commit);
        return commit;
    }

    /// <summary>Fetches <paramref name="artifact"/> into a temporary directory; <c>null</c> when it held no report.</summary>
    /// <param name="artifact">The artifact.</param>
    public async Task<FetchedArtifact?> FetchAsync(Artifact artifact)
    {
        var fetched = new FetchedArtifact();
        if (await actions.DownloadAsync(artifact, fetched.Files.Directory, ct) && fetched.Files.Exists)
            return fetched;
        fetched.Dispose();
        return null;
    }

    private async Task<(Seed? Seed, SeedSource PassedOver)> FromPullRequestAsync(int pr)
    {
        var run = (await ListAsync(ArtifactNames.Run(pr))).MaxBy(artifact => artifact.CreatedAt);
        if (run is null)
            return (null, SeedSource.Master);
        DateTimeOffset? started;
        DateTimeOffset cutoff;
        try
        {
            started = run.WorkflowRun is { } workflowRun ? await actions.RunStartedAsync(workflowRun.Id, ct) : null;
            cutoff = await WeeklyCutoffAsync();
        }
        catch (GitHubException)
        {
            return (null, SeedSource.Unchecked);
        }

        if (started is null)
            return (null, SeedSource.Unchecked);
        if (started < cutoff)
            return (null, SeedSource.Weekly);

        using var fetched = await FetchAsync(run);
        if (fetched is null)
            return (null, SeedSource.Unchecked);
        if (fetched.Files.Setup != await setup.FingerprintAsync("HEAD"))
            return (null, SeedSource.Setup);
        var commit = fetched.Files.Commit is { } sha && await repository.HasCommitAsync(sha, ct) ? sha : null;
        Reports.Place(fetched.Files, commit);
        return (new Seed(SeedSource.PullRequest, commit), SeedSource.PullRequest);
    }

    /// <summary>
    /// When the newest weekly full run that has one published its baseline, skipping a run whose artifacts cannot be
    /// listed; <see cref="DateTimeOffset.MinValue"/> when none has.
    /// </summary>
    /// <exception cref="GitHubException">The weekly runs cannot be listed.</exception>
    private async Task<DateTimeOffset> WeeklyCutoffAsync()
    {
        foreach (var run in await actions.WorkflowRunsAsync(WeeklyWorkflow, ct))
        {
            if ((await IncrementalOfAsync(run)).Where(artifact => !artifact.Expired).Max(artifact => artifact.CreatedAt) is { } published)
                return published;
        }

        return DateTimeOffset.MinValue;
    }

    private async Task<IReadOnlyList<Artifact>> IncrementalOfAsync(long run)
    {
        try
        {
            return await actions.RunArtifactsAsync(run, ArtifactNames.Incremental, ct);
        }
        catch (GitHubException)
        {
            return [];
        }
    }

    private async Task<IReadOnlyList<Artifact>> ListAsync(string name)
    {
        try
        {
            return [.. (await actions.ArtifactsAsync(name, ct)).Where(artifact => !artifact.Expired)];
        }
        catch (GitHubException)
        {
            return [];
        }
    }
}

/// <summary>A fetched artifact's files, in a temporary directory deleted on disposal.</summary>
internal sealed class FetchedArtifact : IDisposable
{
    private readonly ScratchDirectory directory = new();

    public BaselineFiles Files => new(directory.Path);

    public void Dispose() => directory.Dispose();
}
