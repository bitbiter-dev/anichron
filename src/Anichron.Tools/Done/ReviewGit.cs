using Anichron.Tools.Processes;

namespace Anichron.Tools.Done;

/// <summary>A commit reviewed again after a <c>## Done</c>'s <c>Reviewed at</c> sha.</summary>
/// <param name="Sha">Its full sha.</param>
/// <param name="Short">Its short sha.</param>
/// <param name="Subject">Its subject line.</param>
internal sealed record ReviewedCommit(string Sha, string Short, string Subject);

/// <summary>
/// The git reads land and dod share, in <paramref name="workingDirectory"/>: the main checkout, and the change since a
/// <c>## Done</c>'s <c>Reviewed at</c> sha that is reviewed again. That change is each commit after it that is neither a
/// merge nor on origin/master, and each merge after it that differs from git's own (the main checkout's
/// <c>scripts/merge-review.sh --resolved</c>, never the worktree's).
/// </summary>
/// <param name="runner">Starts the processes.</param>
/// <param name="workingDirectory">A directory in the worktree.</param>
/// <param name="errors">Where the script's standard error goes.</param>
internal sealed class ReviewGit(IProcessRunner runner, string workingDirectory, TextWriter errors)
{
    /// <summary>The main checkout's root.</summary>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ReviewGitException">git failed.</exception>
    public async Task<string> MainCheckoutAsync(CancellationToken ct)
        => (await ReadAsync(["worktree", "list", "--porcelain"], ct)).Split('\n')[0]["worktree ".Length..];

    /// <summary>The commits after <paramref name="sha"/> that are neither merges nor on origin/master, oldest first.</summary>
    /// <param name="sha">The reviewed commit.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ReviewGitException">git failed.</exception>
    public Task<List<ReviewedCommit>> CommitsAfterAsync(string sha, CancellationToken ct)
        => CommitsAsync(["--reverse", "--no-merges", $"{sha}..HEAD", "--not", "origin/master"], ct);

    /// <summary>The merges after <paramref name="sha"/> that differ from git's own, oldest first.</summary>
    /// <param name="sha">The reviewed commit.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ReviewGitException">git or the script failed.</exception>
    public async Task<List<ReviewedCommit>> ResolvedMergesAfterAsync(string sha, CancellationToken ct)
    {
        var script = Path.Combine(await MainCheckoutAsync(ct), "scripts", "merge-review.sh");
        var review = await runner.RunAsync(script, ["--resolved", sha], workingDirectory, ct);
        await errors.WriteAsync(review.StandardError.AsMemory(), ct);
        if (review.ExitCode != 0)
            throw new ReviewGitException($"scripts/merge-review.sh --resolved failed: {review.StandardError.TrimEnd()}");
        var merges = (await Task.WhenAll(Lines(review.StandardOutput).Select(merge => FullShaAsync(merge, ct)))).ToHashSet();
        return [.. (await CommitsAsync(["--reverse", "--merges", $"{sha}..HEAD"], ct)).Where(merge => merges.Contains(merge.Sha))];
    }

    /// <summary>Both kinds of change after <paramref name="sha"/>, oldest first.</summary>
    /// <param name="sha">The reviewed commit.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ReviewGitException">git or the script failed.</exception>
    public async Task<List<ReviewedCommit>> ChangesAfterAsync(string sha, CancellationToken ct)
    {
        var again = (await CommitsAfterAsync(sha, ct)).Concat(await ResolvedMergesAfterAsync(sha, ct)).Select(commit => commit.Sha).ToHashSet();
        return [.. (await CommitsAsync(["--reverse", $"{sha}..HEAD"], ct)).Where(commit => again.Contains(commit.Sha))];
    }

    private async Task<string> FullShaAsync(string revision, CancellationToken ct)
        => (await ReadAsync(["rev-parse", revision], ct)).TrimEnd();

    private async Task<List<ReviewedCommit>> CommitsAsync(IReadOnlyList<string> arguments, CancellationToken ct)
        => [.. Lines(await ReadAsync(["rev-list", "--format=%H %h %s", "--no-commit-header", .. arguments], ct))
            .Select(line => line.Split(' ', 3))
            .Select(commit => new ReviewedCommit(commit[0], commit[1], commit[2]))];

    private static List<string> Lines(string output) => [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries)];

    private async Task<string> ReadAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var result = await runner.RunAsync("git", arguments, workingDirectory, ct);
        return result.ExitCode == 0
            ? result.StandardOutput
            : throw new ReviewGitException($"git {arguments[0]} failed: {result.StandardError.TrimEnd()}");
    }
}

/// <summary>A git call or <c>scripts/merge-review.sh</c> failed.</summary>
/// <param name="message">The command and what it printed.</param>
public sealed class ReviewGitException(string message) : Exception(message);
