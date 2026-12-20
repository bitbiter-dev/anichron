using Anichron.Tools.Done;
using Anichron.Tools.Processes;

namespace Anichron.Tools.Dod;

/// <summary>
/// Runs git in <paramref name="workingDirectory"/>; the change since the reviewed commit is <see cref="ReviewGit"/>'s.
/// </summary>
/// <param name="runner">Starts the processes.</param>
/// <param name="workingDirectory">A directory in the worktree.</param>
internal sealed class DodGitCli(IProcessRunner runner, string workingDirectory) : IDodGit
{
    public async Task<string> HeadAsync(CancellationToken ct) => (await ReadAsync(["rev-parse", "HEAD"], ct)).TrimEnd();

    public async Task<string> MergeBaseAsync(CancellationToken ct)
        => (await ReadAsync(["merge-base", "origin/master", "HEAD"], ct)).TrimEnd();

    public async Task<bool> IsAncestorOfHeadAsync(string sha, CancellationToken ct)
        => (await GitAsync(["merge-base", "--is-ancestor", sha, "HEAD"], ct)).ExitCode == 0;

    public async Task<string?> ShowAsync(string revision, string path, CancellationToken ct)
    {
        var result = await GitAsync(["show", $"{revision}:{path}"], ct);
        return result.ExitCode == 0 ? result.StandardOutput : null;
    }

    public async Task<IReadOnlyList<string>> ListAsync(string revision, string directory, CancellationToken ct)
        => Lines(await ReadAsync(["ls-tree", "-r", "--name-only", revision, "--", directory], ct));

    public Task<string> DiffAsync(string baseSha, string head, CancellationToken ct)
        => ReadAsync(["diff", "--no-color", "--no-renames", "--no-ext-diff", $"{baseSha}...{head}"], ct);

    public async Task<IReadOnlyList<Change>> ChangesAfterAsync(string sha, CancellationToken ct)
    {
        List<ReviewedCommit> commits;
        try
        {
            commits = await new ReviewGit(runner, workingDirectory, TextWriter.Null).ChangesAfterAsync(sha, ct);
        }
        catch (ReviewGitException e)
        {
            throw new ToolStopException(e.Message);
        }

        var changes = new List<Change>();
        foreach (var commit in commits)
        {
            var diff = await ReadAsync(["show", "--no-color", "--no-renames", "--no-ext-diff", "--format=", "--remerge-diff", commit.Sha], ct);
            changes.Add(new Change(commit.Short, commit.Subject, diff));
        }

        return changes;
    }

    private static List<string> Lines(string output) => [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries)];

    private Task<ProcessResult> GitAsync(IReadOnlyList<string> arguments, CancellationToken ct)
        => runner.RunAsync("git", ["-c", "core.quotePath=false", .. arguments], workingDirectory, ct);

    private async Task<string> ReadAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var result = await GitAsync(arguments, ct);
        return result.ExitCode == 0
            ? result.StandardOutput
            : throw new ToolStopException($"git {arguments[0]} failed: {result.StandardError.TrimEnd()}");
    }
}
