namespace Anichron.Tools.HandsOn;

/// <summary>The files of <c>tools/hands-on/</c> as a commit holds them.</summary>
/// <param name="Commit">Its full sha.</param>
/// <param name="Index">The index; empty when the commit has none.</param>
/// <param name="Areas">Each area file, by its name without its extension.</param>
internal sealed record CommittedChecks(string Commit, string Index, IReadOnlyDictionary<string, string> Areas);

/// <summary>A commit's checks.</summary>
/// <param name="Commit">Its full sha.</param>
/// <param name="Checklist">The checks; <c>null</c> when they can't be read.</param>
/// <param name="Problem">Why not; <c>null</c> when they can.</param>
internal sealed record ArchivedChecks(string Commit, Checklist? Checklist, string? Problem);

/// <summary>The checks of earlier commits, each commit read once.</summary>
/// <param name="git">The checkout.</param>
internal sealed class CheckArchive(IHandsOnGit git)
{
    private readonly Dictionary<string, ArchivedChecks> read = [];

    /// <summary>The checks at a commit, or <c>null</c> when git doesn't have it, which is looked up again the next time.</summary>
    /// <param name="revision">The commit.</param>
    /// <param name="ct">A signal.</param>
    public async Task<ArchivedChecks?> AtAsync(string revision, CancellationToken ct)
    {
        if (read.TryGetValue(revision, out var known))
            return known;
        if (await git.ChecksAtAsync(revision, ct) is not { } files)
            return null;
        var checks = Archived(files);
        read[files.Commit] = checks;
        return checks;
    }

    private static ArchivedChecks Archived(CommittedChecks files)
    {
        try
        {
            return new ArchivedChecks(files.Commit, Checks.Read(files), null);
        }
        catch (ToolStopException e)
        {
            return new ArchivedChecks(files.Commit, null, e.Message);
        }
    }
}
