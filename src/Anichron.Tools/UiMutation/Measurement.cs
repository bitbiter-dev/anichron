namespace Anichron.Tools.UiMutation;

/// <summary>
/// What a UI mutation run starts from and records: the merge-base, the baseline it seeds, the setup drift it reports,
/// and the commit and setup a written baseline measured.
/// </summary>
/// <param name="repository">The checkout.</param>
/// <param name="seeder">Seeds a baseline from GitHub.</param>
/// <param name="setup">The measurement setup.</param>
/// <param name="paths">The UI's paths.</param>
/// <param name="ct">Stops its git calls.</param>
internal sealed class Measurement(IRepository repository, Seeder seeder, MeasurementSetup setup, UiPaths paths, CancellationToken ct)
{
    public BaselineFiles Baseline => new(paths.Reports);

    /// <summary>The merge-base of <paramref name="reference"/> and HEAD; exit 2 when there is none.</summary>
    /// <param name="reference">The ref.</param>
    /// <exception cref="ToolStopException">There is none.</exception>
    public async Task<string> MergeBaseAsync(string reference)
        => await repository.MergeBaseAsync(reference, ct)
            ?? throw new ToolStopException($"cannot find a merge-base with '{reference}'; fetch it or pass --base <ref>", 2);

    /// <summary>The UI files changed since <paramref name="commit"/>, relative to the UI.</summary>
    /// <param name="commit">The commit.</param>
    public async Task<IReadOnlyList<string>> UiChangedSinceAsync(string commit)
        => [.. (await repository.ChangedAsync(commit, [UiPaths.UiDirectory], deleted: true, ct)).Select(UiPaths.InUi)];

    /// <summary>The commit the local baseline was measured on, when this checkout has it.</summary>
    public async Task<string?> KnownCommitAsync()
        => Baseline.Commit is { } commit && await repository.HasCommitAsync(commit, ct) ? commit : null;

    /// <summary>
    /// Keeps a local baseline whose commit is known; otherwise seeds one, from pull request <paramref name="pr"/>'s run
    /// when given, else from master, and says where from. The commit the baseline was measured on, or <c>null</c>.
    /// </summary>
    /// <param name="pr">The pull request, or <c>null</c>.</param>
    /// <param name="log">Where it says so.</param>
    public async Task<string?> SeedAsync(int? pr, TextWriter log)
    {
        if (Baseline.Exists)
        {
            if (await KnownCommitAsync() is { } known)
            {
                Baseline.DropErrored();
                return known;
            }

            await log.WriteLineAsync("discarding the local baseline; the commit it was measured on is unknown");
            Baseline.Discard();
        }

        var seed = await seeder.SeedAsync(pr);
        await log.WriteLineAsync(seed switch
        {
            null => "no incremental baseline from master; every mutant runs",
            { Source: SeedSource.PullRequest, Commit: null }
                => "seeded the incremental baseline from the PR's run, measured under this setup on a commit this checkout lacks",
            { Source: SeedSource.PullRequest } => $"seeded the incremental baseline from the PR's run at {seed.Commit}",
            { Source: SeedSource.Setup }
                => $"the PR's run was measured under another setup; seeded the incremental baseline from master's artifact at {seed.Commit}",
            { Source: SeedSource.Weekly }
                => $"the PR's run predates the weekly full run; seeded the incremental baseline from master's artifact at {seed.Commit}",
            { Source: SeedSource.Unchecked }
                => $"the PR's run cannot be checked or fetched; seeded the incremental baseline from master's artifact at {seed.Commit}",
            _ => $"seeded the incremental baseline from master's artifact at {seed.Commit}",
        });
        return seed?.Commit;
    }

    /// <summary>Says which setup files changed since <paramref name="commit"/>, when any did.</summary>
    /// <param name="commit">The baseline's commit, or <c>null</c>.</param>
    /// <param name="log">Where it says so.</param>
    public async Task NoteDriftAsync(string? commit, TextWriter log)
    {
        var drift = await DriftAsync(commit);
        if (drift.Count > 0)
        {
            await log.WriteLineAsync(
                $"the measurement setup changed since the baseline's commit: {string.Join(' ', drift)}; incremental here, the master push re-measures every mutant");
        }
    }

    /// <summary>
    /// Records what a written baseline measured: nothing under an uncommitted setup; the seed's commit and setup when
    /// the setup drifted since the seed and not every mutant ran; otherwise HEAD and its setup.
    /// </summary>
    /// <param name="everyMutant">Whether the run re-measured every mutant.</param>
    public async Task RecordAsync(bool everyMutant)
    {
        if (await setup.IsDirtyAsync())
        {
            Baseline.Forget();
            return;
        }

        var commit = everyMutant ? null : await KnownCommitAsync();
        if (commit is null || (await DriftAsync(commit)).Count == 0)
            commit = await repository.HeadAsync(ct);
        Baseline.Record(commit, await setup.FingerprintAsync(commit));
    }

    private async Task<IReadOnlyList<string>> DriftAsync(string? commit)
        => commit is null ? [] : [.. (await setup.DriftAsync(commit)).Select(UiPaths.InUi)];
}
