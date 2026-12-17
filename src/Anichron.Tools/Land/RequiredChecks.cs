namespace Anichron.Tools.Land;

internal static class RequiredChecks
{
    /// <summary>
    /// Whether <paramref name="view"/> shows every required check passed at <paramref name="sha"/>: the PR
    /// ready and not BEHIND, and the newest <c>CI gate</c> and <c>CodeQL</c> each a success, once all of
    /// that name completed (neutral is how CodeQL passes).
    /// </summary>
    /// <param name="view">The PR, or <c>null</c> when it was not read.</param>
    /// <param name="sha">The head that must have passed.</param>
    public static bool Passed(PullRequestView? view, string sha)
        => view is not null
            && view.HeadRefOid == sha
            && !view.IsDraft
            && view.MergeStateStatus != "BEHIND"
            && Newest(view, "CI gate")?.Conclusion == "SUCCESS"
            && Newest(view, "CodeQL")?.Conclusion is "SUCCESS" or "NEUTRAL";

    private static CheckRun? Newest(PullRequestView view, string name)
    {
        var runs = view.StatusCheckRollup.Where(check => check.Name == name).ToList();
        return runs.TrueForAll(check => check.Status == "COMPLETED") ? runs.MaxBy(check => check.CompletedAt) : null;
    }
}
