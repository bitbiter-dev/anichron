namespace Anichron.Tools.UiMutation;

/// <summary>The repository's own scripts the UI mutation commands call.</summary>
internal interface IUiScripts
{
    /// <summary>
    /// Each of <paramref name="files"/>, relative to the UI, that <c>stryker.config.json</c>'s mutate list leaves out
    /// (<c>scripts/ui-mutation-scope.mjs</c>). Throws <see cref="UiMutationStopException"/> when the check cannot run.
    /// </summary>
    /// <param name="paths">The checkout.</param>
    /// <param name="files">The files.</param>
    Task<IReadOnlyList<string>> OutOfScopeAsync(UiPaths paths, IReadOnlyList<string> files);

    /// <summary>
    /// <c>scripts/mutation-report.sh tally</c> of <paramref name="report"/>, or what it printed when it refused.
    /// </summary>
    /// <param name="paths">The checkout.</param>
    /// <param name="report">The report.</param>
    Task<Tally> TallyAsync(UiPaths paths, string report);
}

/// <summary>A report's tally, or <see cref="Refusal"/> when there is none.</summary>
/// <param name="Detected">The detected mutants.</param>
/// <param name="Total">The detectable mutants.</param>
/// <param name="Score">The score, as the tally prints it.</param>
/// <param name="Refusal">Why the tally refused, or <c>null</c>.</param>
internal sealed record Tally(int Detected, int Total, string Score, string? Refusal);
