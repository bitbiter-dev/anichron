namespace Anichron.Tools.ArchReview;

/// <summary><see cref="IReviewGit"/> on the shared <see cref="GitCli"/>.</summary>
/// <param name="git">The checkout's git.</param>
internal sealed class ReviewGitPort(GitCli git) : IReviewGit
{
    public Task<bool> FetchMasterAsync(CancellationToken ct) => git.FetchMasterAsync(ct);

    public Task<string?> ResolveAsync(string revision, CancellationToken ct) => git.ResolveAsync(revision, ct);

    public Task<bool> IsAncestorAsync(string ancestor, string descendant, CancellationToken ct) => git.IsAncestorAsync(ancestor, descendant, ct);

    public Task<IReadOnlyDictionary<string, string>> ReviewRefsAsync(CancellationToken ct) => git.RemoteRefsAsync($"{ReviewMarks.Prefix}*", ct);

    public Task<bool> PushAsync(string commit, string reference, CancellationToken ct) => git.PushRefAsync(commit, reference, ct);
}
