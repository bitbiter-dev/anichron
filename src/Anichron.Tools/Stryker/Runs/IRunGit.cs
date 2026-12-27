namespace Anichron.Tools.Stryker.Runs;

/// <summary>What a run's record reads from git.</summary>
internal interface IRunGit
{
    /// <summary>The git directory every worktree of the checkout shares.</summary>
    /// <param name="ct">A signal.</param>
    Task<string> CommonDirectoryAsync(CancellationToken ct);

    /// <summary>The branch, or <c>null</c> on a detached HEAD.</summary>
    /// <param name="ct">A signal.</param>
    Task<string?> BranchAsync(CancellationToken ct);

    Task<string> HeadAsync(CancellationToken ct);

    /// <summary>A hash of the working tree's files under <paramref name="pathspecs"/>, then <paramref name="appended"/>.</summary>
    /// <param name="pathspecs">The files.</param>
    /// <param name="appended">Lines hashed after them.</param>
    /// <param name="ct">A signal.</param>
    Task<string> FingerprintAsync(IReadOnlyList<string> pathspecs, IReadOnlyList<string> appended, CancellationToken ct);
}

/// <summary><see cref="IRunGit"/> on the shared <see cref="GitCli"/>.</summary>
/// <param name="git">The checkout's git.</param>
internal sealed class RunGitPort(GitCli git) : IRunGit
{
    public Task<string> CommonDirectoryAsync(CancellationToken ct) => git.CommonDirectoryAsync(ct);

    public Task<string?> BranchAsync(CancellationToken ct) => git.BranchAsync(ct);

    public Task<string> HeadAsync(CancellationToken ct) => git.HeadAsync(ct);

    public Task<string> FingerprintAsync(IReadOnlyList<string> pathspecs, IReadOnlyList<string> appended, CancellationToken ct)
        => git.WorkingFingerprintAsync(pathspecs, appended, ct);
}
