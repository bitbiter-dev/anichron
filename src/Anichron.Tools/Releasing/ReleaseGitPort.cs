using Anichron.Tools.Terminal;

namespace Anichron.Tools.Releasing;

/// <summary><see cref="IReleaseGit"/> on the shared <see cref="GitCli"/>.</summary>
/// <param name="git">The checkout's git.</param>
/// <param name="ink">Whether a diff is coloured.</param>
internal sealed class ReleaseGitPort(GitCli git, Ink ink) : IReleaseGit
{
    private static string[] Configuration => ["src/docker-compose.yml", "src/.env.example", "docs/self-hosting.md"];

    public Task<bool> FetchMasterAsync(CancellationToken ct) => git.FetchMasterAsync(ct);

    public Task<IReadOnlyDictionary<string, string>> TagsAsync(CancellationToken ct) => git.RemoteTagsAsync("v*", ct);

    public Task<IReadOnlyList<ListedCommit>> MasterCommitsAsync(int count, CancellationToken ct) => git.MasterCommitsAsync(count, ct);

    public Task<bool> IsOnMasterAsync(string commit, CancellationToken ct) => git.IsOnMasterAsync(commit, ct);

    public Task<string?> SignersAsync(string commit, CancellationToken ct) => git.ShowAsync(commit, ".github/release-signers", ct);

    public async Task<string> ConfigurationChangesAsync(string tag, string commit, CancellationToken ct)
        => await git.FetchTagAsync(tag, ct)
            ? await git.DiffPathsAsync(tag, commit, Configuration, ink.IsOn, ct)
            : throw new ToolStopException($"cannot fetch {tag}");

    public Task<bool> SignTagAsync(string tag, string commit, SigningKey key, CancellationToken ct)
        => git.SignTagAsync(tag, commit, key.PublicKey, key.Program, key.Environment(), ct);

    public Task<bool> DeleteTagAsync(string tag, CancellationToken ct) => git.DeleteTagAsync(tag, ct);

    public Task<bool> PushTagAsync(string tag, CancellationToken ct) => git.PushTagAsync(tag, ct);
}
