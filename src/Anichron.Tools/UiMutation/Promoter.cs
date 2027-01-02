namespace Anichron.Tools.UiMutation;

/// <summary>What a master push publishes as the UI baseline, as CI's <c>ui-baseline</c> job reads it.</summary>
internal enum Promotion
{
    /// <summary>The setup changed, or a red baseline cannot be listed or fetched: a full run re-measures every mutant.</summary>
    Remeasure = 0,

    /// <summary>The pull request's file, measured on HEAD's tree under HEAD's setup.</summary>
    Promoted = 1,

    /// <summary>Master's baseline, whose commit has the same UI files as HEAD.</summary>
    Carried = 2,

    /// <summary>Master's baseline, behind HEAD's UI files: an incremental run from its commit brings it up.</summary>
    Stale = 3,

    /// <summary>No baseline: a full run makes one.</summary>
    Missing = 4,

    /// <summary>Master's red baseline without its undetected mutants: a run from its commit re-tests them, and what changed since.</summary>
    Red = 5,
}

/// <summary>Puts the UI baseline describing HEAD in the reports, for a master push to publish.</summary>
/// <param name="repository">The checkout.</param>
/// <param name="actions">GitHub Actions.</param>
/// <param name="seeder">Seeds master's baseline.</param>
/// <param name="setup">The measurement setup.</param>
/// <param name="paths">The UI's paths.</param>
/// <param name="ct">Stops its git calls.</param>
internal sealed class Promoter(IRepository repository, IActions actions, Seeder seeder, MeasurementSetup setup, UiPaths paths, CancellationToken ct)
{
    /// <summary>
    /// Decides and places the baseline, says why on <paramref name="log"/>, and prints <c>baseline=</c>, <c>full=</c>,
    /// <c>measure=</c> and, for <see cref="Promotion.Stale"/> and <see cref="Promotion.Red"/>, <c>commit=</c> to <paramref name="output"/>.
    /// </summary>
    /// <param name="output">Where the outputs go, for <c>$GITHUB_OUTPUT</c>.</param>
    /// <param name="log">Where the reason goes.</param>
    public async Task PromoteAsync(TextWriter output, TextWriter log)
    {
        var (promotion, reason, commit) = await DecideAsync(log);
        await log.WriteLineAsync(reason);
        if (commit is not null)
            await output.WriteLineAsync($"commit={commit}");
        await output.WriteLineAsync($"baseline={promotion.ToString().ToLowerInvariant()}");
        await output.WriteLineAsync($"full={(promotion is Promotion.Remeasure or Promotion.Missing ? "true" : "false")}");
        await output.WriteLineAsync($"measure={(promotion is Promotion.Stale or Promotion.Red ? "true" : "false")}");
    }

    private async Task<(Promotion Promotion, string Reason, string? Commit)> DecideAsync(TextWriter log)
    {
        if (await repository.HasParentAsync(ct) && await setup.DiffersAsync("HEAD^", "HEAD"))
            return (Promotion.Remeasure, "the push changed the measurement setup; a full run re-measures every mutant", null);

        if (await DecideRedAsync() is { } red)
            return red;

        var name = ArtifactNames.PullRequest(await repository.HeadTreeAsync(ct));
        if (await PromoteAsync(name, log))
            return (Promotion.Promoted, $"promoted the pull request's artifact {name}", null);

        if (await seeder.FromMasterAsync() is not { } commit)
            return (Promotion.Missing, $"no usable {name} and no baseline from master", null);
        if (await setup.DiffersAsync(commit, "HEAD"))
        {
            new BaselineFiles(paths.Reports).Discard();
            return (Promotion.Remeasure, $"no usable {name}; master's baseline at {commit} predates the measurement setup", null);
        }

        return await repository.DiffersAsync(commit, "HEAD", [UiPaths.UiDirectory], ct)
            ? (Promotion.Stale, $"no usable {name}; master's baseline at {commit} is behind the UI files", commit)
            : (Promotion.Carried, $"no usable {name}; master's baseline at {commit} has the same UI files", null);
    }

    /// <summary>
    /// What the red baseline decides, <c>null</c> when none applies under HEAD's setup. One that cannot be listed or
    /// fetched is re-measured, so that no pull request's file is promoted over it.
    /// </summary>
    private async Task<(Promotion Promotion, string Reason, string? Commit)?> DecideRedAsync()
    {
        MasterBaseline? red;
        try
        {
            red = await seeder.NewestRedAsync();
        }
        catch (GitHubException)
        {
            return (Promotion.Remeasure, "cannot list master's red baselines; a full run re-measures every mutant", null);
        }

        if (red is null || await setup.DiffersAsync(red.Commit, "HEAD"))
            return null;
        return await seeder.FromRedAsync(red)
            ? (Promotion.Red, $"master's red baseline at {red.Commit} left mutants undetected; they are re-tested with what changed since", red.Commit)
            : (Promotion.Remeasure, $"cannot fetch master's red baseline at {red.Commit}; a full run re-measures every mutant", null);
    }

    private async Task<bool> PromoteAsync(string name, TextWriter log)
    {
        Artifact? artifact;
        try
        {
            artifact = (await actions.ArtifactsAsync(name, ct)).FirstOrDefault(listed => !listed.Expired);
        }
        catch (GitHubException)
        {
            return false;
        }

        if (artifact is null)
            return false;
        using var fetched = await seeder.FetchAsync(artifact);
        if (fetched is null)
        {
            await log.WriteLineAsync($"cannot fetch the pull request's artifact {name}");
            return false;
        }

        if (fetched.Files.Setup != await setup.FingerprintAsync("HEAD"))
        {
            await log.WriteLineAsync($"the pull request's artifact {name} was measured under another setup");
            return false;
        }

        new BaselineFiles(paths.Reports).PlaceReport(fetched.Files);
        return true;
    }
}
