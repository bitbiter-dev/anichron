namespace Anichron.Tools.HandsOn;

/// <summary>The git calls the wizard makes to tell what the testbed's build holds and how far it is behind master.</summary>
internal interface IHandsOnGit
{
    /// <summary>Fetches origin/master; whether it could.</summary>
    /// <param name="ct">A signal.</param>
    Task<bool> FetchMasterAsync(CancellationToken ct);

    /// <summary>How many commits origin/master has that <paramref name="revision"/> has not, or <c>null</c> when git cannot tell.</summary>
    /// <param name="revision">The build's commit.</param>
    /// <param name="ct">A signal.</param>
    Task<int?> CommitsBehindMasterAsync(string revision, CancellationToken ct);

    /// <summary>Whether <paramref name="revision"/> has <paramref name="commit"/>; <c>false</c> too when git cannot tell.</summary>
    /// <param name="revision">The build's commit.</param>
    /// <param name="commit">The commit looked for.</param>
    /// <param name="ct">A signal.</param>
    Task<bool> HasCommitAsync(string revision, string commit, CancellationToken ct);
}
