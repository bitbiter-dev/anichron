namespace Anichron.Tools.HandsOn;

/// <summary>The git calls the wizard makes to tell how far the testbed's build is behind master.</summary>
internal interface IHandsOnGit
{
    /// <summary>Fetches origin/master; whether it could.</summary>
    /// <param name="ct">A signal.</param>
    Task<bool> FetchMasterAsync(CancellationToken ct);

    /// <summary>How many commits origin/master has that <paramref name="revision"/> has not, or <c>null</c> when git cannot tell.</summary>
    /// <param name="revision">The build's commit.</param>
    /// <param name="ct">A signal.</param>
    Task<int?> CommitsBehindMasterAsync(string revision, CancellationToken ct);
}
