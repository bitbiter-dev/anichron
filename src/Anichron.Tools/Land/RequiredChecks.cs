namespace Anichron.Tools.Land;

/// <summary>Judges the PR's required checks: those master's branch protection names, each as it reported.</summary>
internal static class RequiredChecks
{
    /// <summary>Every required check: as it reported, or pending until it does.</summary>
    /// <param name="names">The checks the branch requires.</param>
    /// <param name="reported">Those that have reported.</param>
    public static IReadOnlyList<RequiredCheck> Of(IReadOnlyList<string> names, IReadOnlyList<RequiredCheck> reported)
        => [.. reported, .. names.Except(reported.Select(check => check.Name)).Select(name => new RequiredCheck(name, "pending"))];

    /// <summary>Whether every required check has reported and none is pending.</summary>
    /// <param name="checks">The PR's required checks.</param>
    public static bool Settled(IReadOnlyList<RequiredCheck> checks)
        => checks.Count > 0 && checks.All(check => check.Bucket != "pending");

    /// <summary>The required checks that failed or were cancelled, as <c>name: bucket</c>.</summary>
    /// <param name="checks">The PR's required checks.</param>
    public static IReadOnlyList<string> Failing(IReadOnlyList<RequiredCheck> checks)
        => [.. checks.Where(check => check.Bucket is "fail" or "cancel").Select(check => $"{check.Name}: {check.Bucket}")];

    /// <summary>
    /// Whether <paramref name="view"/> and <paramref name="checks"/> show every required check passed at
    /// <paramref name="sha"/>: the PR ready and not BEHIND, and its required checks settled with none failing.
    /// </summary>
    /// <param name="view">The PR, or <c>null</c> when it was not read.</param>
    /// <param name="checks">Its required checks, or <c>null</c> when they were not read.</param>
    /// <param name="sha">The head that must have passed.</param>
    public static bool Passed(PullRequestView? view, IReadOnlyList<RequiredCheck>? checks, string sha)
        => view is not null
            && checks is not null
            && view.HeadRefOid == sha
            && !view.IsDraft
            && view.MergeStateStatus != "BEHIND"
            && Settled(checks)
            && Failing(checks).Count == 0;
}
