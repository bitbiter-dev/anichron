namespace Anichron.Tools.HandsOn;

/// <summary><see cref="IHandsOnGit"/> on the shared <see cref="GitCli"/>.</summary>
/// <param name="git">The checkout's git.</param>
internal sealed class HandsOnGitPort(GitCli git) : IHandsOnGit
{
    private const string folder = "tools/hands-on";

    public Task<bool> FetchMasterAsync(CancellationToken ct) => git.FetchMasterAsync(ct);

    public Task<int?> CommitsBehindMasterAsync(string revision, CancellationToken ct) => git.CommitsBehindMasterAsync(revision, ct);

    public Task<bool> HasCommitAsync(string revision, string commit, CancellationToken ct) => git.IsAncestorAsync(commit, revision, ct);

    public async Task<CommittedChecks?> ChecksAtAsync(string revision, CancellationToken ct)
    {
        if (await git.ResolveAsync(revision, ct) is not { } commit)
            return null;
        var areas = new Dictionary<string, string>();
        foreach (var file in (await git.ListAsync(commit, $"{folder}/areas", ct)).Where(file => Path.GetExtension(file) == ".json"))
            areas[Path.GetFileNameWithoutExtension(file)] = $"{await git.ShowAsync(commit, file, ct)}";
        return new CommittedChecks(commit, $"{await git.ShowAsync(commit, $"{folder}/checks.json", ct)}", areas);
    }
}
