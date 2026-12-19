using Anichron.Tools.Done;
using Anichron.Tools.Processes;

namespace Anichron.Tools.Land;

/// <summary>
/// Runs git in <paramref name="worktree"/>, and <c>scripts/merge-review.sh --check</c> from it, writing what they print
/// to <paramref name="log"/> unless a method reads it. The change since the reviewed commit and the main checkout are
/// <see cref="ReviewGit"/>'s, which runs the main checkout's <c>scripts/merge-review.sh --resolved</c>.
/// </summary>
/// <param name="runner">Starts the processes.</param>
/// <param name="worktree">The root of the worktree being landed.</param>
/// <param name="log">Where git's messages go.</param>
internal sealed class GitCli(IProcessRunner runner, string worktree, TextWriter log) : IGit
{
    private const string originMaster = "origin/master";

    private string MergeReview => Path.Combine(worktree, "scripts", "merge-review.sh");

    public async Task<string?> BranchAsync()
    {
        var result = await GitAsync(worktree, "symbolic-ref", "--quiet", "--short", "HEAD");
        return result.ExitCode == 0 ? result.StandardOutput.TrimEnd() : null;
    }

    public async Task<bool> IsCleanAsync()
        => (await ReadAsync(worktree, "status", "--porcelain")).Length == 0;

    public async Task<string> HeadAsync() => (await ReadAsync(worktree, "rev-parse", "HEAD")).TrimEnd();

    public Task<bool> FetchMasterAsync() => SucceedsAsync(worktree, "fetch", "--quiet", "origin", "master");

    public async Task<bool> MergeMasterAsync()
    {
        if (await SucceedsAsync(worktree, "merge", "--quiet", "--no-edit", originMaster))
            return true;
        await GitAsync(worktree, "merge", "--abort");
        return false;
    }

    public async Task<bool> MergesReviewedAsync()
        => (await ShownAsync(await runner.RunAsync(MergeReview, ["--check", originMaster], worktree, CancellationToken.None))).ExitCode == 0;

    public async Task<string?> RemoteHeadAsync(string branch)
    {
        var line = await ReadAsync(worktree, "ls-remote", "origin", $"refs/heads/{branch}");
        return line.Length == 0 ? null : line.Split('\t')[0];
    }

    public Task<bool> PushAsync(string branch)
        => SucceedsAsync(worktree, "push", "--quiet", "--set-upstream", "origin", branch);

    public async Task<bool> MergesCleanlyAsync(string sha)
        => (await GitAsync(worktree, "merge-tree", "--write-tree", originMaster, sha)).ExitCode == 0;

    public async Task<bool> IsAncestorOfHeadAsync(string sha)
        => (await GitAsync(worktree, "merge-base", "--is-ancestor", sha, "HEAD")).ExitCode == 0;

    public async Task<string?> ShowAsync(string revision, string path)
    {
        var result = await GitAsync(worktree, "show", $"{revision}:{path}");
        return result.ExitCode == 0 ? result.StandardOutput : null;
    }

    public async Task<IReadOnlyList<string>> CommitsAfterAsync(string sha)
        => [.. (await ReviewedAsync(review => review.CommitsAfterAsync(sha, CancellationToken.None))).Select(commit => $"{commit.Short} {commit.Subject}")];

    public async Task<IReadOnlyList<string>> ResolvedMergesAsync(string sha)
        => [.. (await ReviewedAsync(review => review.ResolvedMergesAfterAsync(sha, CancellationToken.None))).Select(merge => merge.Short)];

    public async Task<string> TopLevelAsync() => (await ReadAsync(worktree, "rev-parse", "--show-toplevel")).TrimEnd();

    public Task<string> MainCheckoutAsync() => ReviewedAsync(review => review.MainCheckoutAsync(CancellationToken.None));

    public Task<bool> RemoveWorktreeAsync(string mainCheckout, string worktree)
        => SucceedsAsync(mainCheckout, "worktree", "remove", worktree);

    public Task<bool> DeleteBranchAsync(string mainCheckout, string branch)
        => SucceedsAsync(mainCheckout, "branch", "--quiet", "-D", branch);

    public Task<bool> PruneAsync(string mainCheckout) => SucceedsAsync(mainCheckout, "fetch", "--quiet", "--prune", "origin");

    private async Task<T> ReviewedAsync<T>(Func<ReviewGit, Task<T>> read)
    {
        try
        {
            return await read(new ReviewGit(runner, worktree, log));
        }
        catch (ReviewGitException e)
        {
            throw new GitException(e.Message);
        }
    }

    private Task<ProcessResult> GitAsync(string directory, params string[] arguments)
        => runner.RunAsync("git", arguments, directory, CancellationToken.None);

    private async Task<bool> SucceedsAsync(string directory, params string[] arguments)
        => (await ShownAsync(await GitAsync(directory, arguments))).ExitCode == 0;

    private async Task<string> ReadAsync(string directory, params string[] arguments)
    {
        var result = await GitAsync(directory, arguments);
        return result.ExitCode == 0
            ? result.StandardOutput
            : throw new GitException($"git {arguments[0]} failed: {result.StandardError.TrimEnd()}");
    }

    private async Task<ProcessResult> ShownAsync(ProcessResult result)
    {
        await log.WriteAsync(result.StandardOutput);
        await log.WriteAsync(result.StandardError);
        return result;
    }
}
