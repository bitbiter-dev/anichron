using Anichron.Tools.Processes;

namespace Anichron.Tools.Dod;

/// <summary>
/// Runs git in <paramref name="workingDirectory"/>, and the main checkout's <c>scripts/merge-review.sh</c>, never the
/// worktree's.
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
        var commits = Lines(await ReadAsync(["rev-list", "--no-merges", $"{sha}..HEAD", "--not", "origin/master"], ct)).ToHashSet();
        var script = Path.Combine(await MainCheckoutAsync(ct), "scripts", "merge-review.sh");
        var review = await runner.RunAsync(script, ["--resolved", sha], workingDirectory, ct);
        if (review.ExitCode != 0)
            throw new DodStopException($"scripts/merge-review.sh --resolved failed: {review.StandardError.TrimEnd()}");
        var merges = new HashSet<string>();
        foreach (var merge in Lines(review.StandardOutput))
            merges.Add((await ReadAsync(["rev-parse", merge], ct)).TrimEnd());

        var changes = new List<Change>();
        foreach (var line in Lines(await ReadAsync(["rev-list", "--reverse", "--format=%H %h %s", "--no-commit-header", $"{sha}..HEAD"], ct)))
        {
            var commit = line.Split(' ', 3);
            var merge = merges.Contains(commit[0]);
            if (!merge && !commits.Contains(commit[0]))
                continue;
            string[] show = merge ? ["--remerge-diff"] : [];
            var diff = await ReadAsync(["show", "--no-color", "--no-renames", "--no-ext-diff", "--format=", .. show, commit[0]], ct);
            changes.Add(new Change(commit[1], commit.ElementAtOrDefault(2) ?? "", diff));
        }

        return changes;
    }

    private async Task<string> MainCheckoutAsync(CancellationToken ct)
        => (await ReadAsync(["worktree", "list", "--porcelain"], ct)).Split('\n')[0]["worktree ".Length..];

    private static List<string> Lines(string output) => [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries)];

    private Task<ProcessResult> GitAsync(IReadOnlyList<string> arguments, CancellationToken ct)
        => runner.RunAsync("git", ["-c", "core.quotePath=false", .. arguments], workingDirectory, ct);

    private async Task<string> ReadAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var result = await GitAsync(arguments, ct);
        return result.ExitCode == 0
            ? result.StandardOutput
            : throw new DodStopException($"git {arguments[0]} failed: {result.StandardError.TrimEnd()}");
    }
}
