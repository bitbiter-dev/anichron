namespace Anichron.Tools.Dod;

/// <summary><see cref="IDodGit"/> on the shared <see cref="GitCli"/>.</summary>
/// <param name="git">The checkout's git.</param>
internal sealed class DodGitPort(GitCli git) : IDodGit
{
    public Task<string> HeadAsync(CancellationToken ct) => git.HeadAsync(ct);

    public Task<bool> IsAncestorOfHeadAsync(string sha, CancellationToken ct) => git.IsAncestorOfHeadAsync(sha, ct);

    public Task<string?> ShowAsync(string revision, string path, CancellationToken ct)
        => revision == IDodGit.WorkingTree ? git.WorkingTextAsync(path, ct) : git.ShowAsync(revision, path, ct);

    public Task<IReadOnlyList<string>> ListAsync(string revision, string directory, CancellationToken ct)
        => revision == IDodGit.WorkingTree ? git.WorkingFilesAsync([directory], ct) : git.ListAsync(revision, directory, ct);

    public Task<string?> MergeBaseAsync(string reference, CancellationToken ct) => git.MergeBaseAsync(reference, ct);

    public Task<string> DiffAsync(string baseSha, string head, CancellationToken ct) => git.DiffAsync(baseSha, head, ct);

    public async Task<IReadOnlyList<Change>> ChangesAfterAsync(string sha, CancellationToken ct)
    {
        var change = await git.ChangeSinceAsync(sha, ct);
        var again = change.Commits.Concat(change.Merges).Select(commit => commit.Sha).ToHashSet();
        var changes = new List<Change>();
        foreach (var commit in (await git.CommitsAfterAsync(sha, ct)).Where(commit => again.Contains(commit.Sha)))
            changes.Add(new Change(commit.Short, commit.Subject, await git.CommitDiffAsync(commit.Sha, ct)));
        return changes;
    }
}
