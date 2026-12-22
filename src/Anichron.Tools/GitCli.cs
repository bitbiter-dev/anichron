using Anichron.Tools.Dod;
using Anichron.Tools.HandsOn;
using Anichron.Tools.Land;
using Anichron.Tools.Mutation;
using Anichron.Tools.NextWork;
using Anichron.Tools.Processes;
using Anichron.Tools.Reports;
using Anichron.Tools.UiMutation;
using System.Globalization;

namespace Anichron.Tools;

/// <summary>A commit, as git lists it.</summary>
/// <param name="Sha">Its full sha.</param>
/// <param name="Short">Its short sha.</param>
/// <param name="Subject">Its subject line.</param>
internal sealed record ListedCommit(string Sha, string Short, string Subject);

/// <summary>The change reviewed again after a <c>## Done</c>'s <c>Reviewed at</c> sha (<see cref="GitCli.ChangeSinceAsync"/>).</summary>
/// <param name="Commits">The commits that are neither merges nor on origin/master, oldest first.</param>
/// <param name="Merges">The merges that differ from git's own, oldest first.</param>
internal sealed record ReviewedChange(IReadOnlyList<ListedCommit> Commits, IReadOnlyList<ListedCommit> Merges);

/// <summary>
/// Every git call a tool makes, each tool through its own interface. Git runs at the top level of the checkout
/// <paramref name="workingDirectory"/> is in, with <c>core.quotePath=false</c>, so paths are relative to it and never
/// quoted. A call that should not fail throws <see cref="GitException"/>; what a change, a push or a script prints goes
/// to <paramref name="log"/>.
/// </summary>
/// <param name="runner">Starts git and the scripts.</param>
/// <param name="workingDirectory">A directory in the checkout.</param>
/// <param name="log">Where git's and the scripts' messages go.</param>
internal sealed class GitCli(IProcessRunner runner, string workingDirectory, TextWriter log)
    : IGit, IMutationGit, IDodGit, IRepository, IHandsOnGit, IWorktrees, ICheckout
{
    private const string originMaster = "origin/master";
    private string? root;

    public async Task<string> TopLevelAsync(CancellationToken ct)
        => root ??= (await CheckedAsync(workingDirectory, ["rev-parse", "--show-toplevel"], ct)).TrimEnd('\n');

    public async Task<string> HeadAsync(CancellationToken ct) => (await ReadAsync(["rev-parse", "HEAD"], ct)).TrimEnd();

    public async Task<string> HeadTreeAsync(CancellationToken ct) => (await ReadAsync(["rev-parse", "HEAD^{tree}"], ct)).TrimEnd();

    public Task<bool> HasParentAsync(CancellationToken ct) => SucceedsAsync(["rev-parse", "-q", "--verify", "HEAD^"], ct);

    public Task<bool> HasCommitAsync(string sha, CancellationToken ct) => SucceedsAsync(["cat-file", "-e", $"{sha}^{{commit}}"], ct);

    public async Task<string?> BranchAsync(CancellationToken ct)
    {
        var result = await GitAsync(["symbolic-ref", "--quiet", "--short", "HEAD"], ct);
        return result.ExitCode == 0 ? result.StandardOutput.TrimEnd() : null;
    }

    public async Task<string?> MergeBaseAsync(string reference, CancellationToken ct)
    {
        var result = await GitAsync(["merge-base", reference, "HEAD"], ct);
        return result.ExitCode == 0 ? result.StandardOutput.TrimEnd() : null;
    }

    public Task<bool> IsAncestorOfHeadAsync(string sha, CancellationToken ct) => SucceedsAsync(["merge-base", "--is-ancestor", sha, "HEAD"], ct);

    public async Task<int> DepthAsync(string sha, CancellationToken ct)
        => int.Parse(await ReadAsync(["rev-list", "--count", sha], ct), CultureInfo.InvariantCulture);

    public async Task<int?> CommitsBehindMasterAsync(string revision, CancellationToken ct)
    {
        var result = await GitAsync(["rev-list", "--count", $"{revision}..{originMaster}"], ct);
        return result.ExitCode == 0 && int.TryParse(result.StandardOutput, CultureInfo.InvariantCulture, out var count) ? count : null;
    }

    /// <summary>The file <paramref name="path"/> at <paramref name="revision"/>, or <c>null</c> when it has none.</summary>
    /// <param name="revision">The commit.</param>
    /// <param name="path">The file, from the top level.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="GitException">git cannot read <paramref name="revision"/>.</exception>
    public async Task<string?> ShowAsync(string revision, string path, CancellationToken ct)
        => (await ReadAsync(["ls-tree", revision, "--", path], ct)).Length == 0 ? null : await ReadAsync(["show", $"{revision}:{path}"], ct);

    public async Task<string?> WorkingTextAsync(string path, CancellationToken ct)
    {
        var file = Path.Combine(await TopLevelAsync(ct), path);
        return File.Exists(file) ? await File.ReadAllTextAsync(file, ct) : null;
    }

    public async Task<IReadOnlyList<string>> ListAsync(string revision, string directory, CancellationToken ct)
        => Lines(await ReadAsync(["ls-tree", "-r", "--name-only", revision, "--", directory], ct));

    public async Task<IReadOnlyList<string>> TrackedAsync(string path, CancellationToken ct) => Lines(await ReadAsync(["ls-files", "--", path], ct));

    public async Task<IReadOnlyList<string>> ChangedAsync(
        string mergeBase, IReadOnlyList<string> pathspecs, bool deleted, CancellationToken ct)
    {
        string[] filter = deleted ? [] : ["--diff-filter=d"];
        var diff = await ReadAsync(["diff", "-z", "--name-only", "--no-renames", .. filter, mergeBase, "--", .. pathspecs], ct);
        var untracked = await ReadAsync(["ls-files", "-z", "--others", "--exclude-standard", "--", .. pathspecs], ct);
        return [.. Split(diff, '\0').Union(Split(untracked, '\0')).Order(StringComparer.Ordinal)];
    }

    public async Task<bool> IsDirtyAsync(IReadOnlyList<string> paths, CancellationToken ct)
        => (await ReadAsync(["status", "--porcelain", "--", .. paths], ct)).Length > 0;

    public async Task<bool> DiffersAsync(string from, string to, IReadOnlyList<string> paths, CancellationToken ct)
        => !await SucceedsAsync(["diff", "--quiet", from, to, "--", .. paths], ct);

    public Task<string> DiffAsync(string baseSha, string head, CancellationToken ct)
        => ReadAsync(["diff", "--no-color", "--no-renames", "--no-ext-diff", $"{baseSha}...{head}"], ct);

    public async Task<string> DiffFilesAsync(string before, string after, CancellationToken ct)
    {
        var result = await GitAsync(["diff", "--no-index", "--no-color", "--no-ext-diff", "-U0", "--ignore-cr-at-eol", before, after], ct);
        return result.ExitCode <= 1
            ? result.StandardOutput
            : throw new GitException($"cannot diff {after}: {result.StandardError.TrimEnd()}");
    }

    public async Task<string> FingerprintAsync(string commit, IReadOnlyList<string> paths, IReadOnlyList<string> appended, CancellationToken ct)
    {
        using var scratch = new ScratchDirectory();
        var entries = Path.Combine(scratch.Path, "entries");
        await File.WriteAllTextAsync(entries, await ReadAsync(["ls-tree", commit, "--", .. paths], ct) + string.Concat(appended.Select(line => $"{line}\n")), ct);
        return (await ReadAsync(["hash-object", "--no-filters", entries], ct)).TrimEnd();
    }

    public Task<bool> FetchMasterAsync(CancellationToken ct) => ShownAsync(["fetch", "--quiet", "origin", "master"], ct);

    public async Task<bool> MergeMasterAsync(CancellationToken ct)
    {
        if (await ShownAsync(["merge", "--quiet", "--no-edit", originMaster], ct))
            return true;
        await GitAsync(["merge", "--abort"], CancellationToken.None);
        return false;
    }

    public async Task<bool> MergesReviewedAsync(CancellationToken ct)
    {
        var top = await TopLevelAsync(ct);
        return await ShownAsync(await runner.RunAsync(Path.Combine(top, "scripts", "merge-review.sh"), ["--check", originMaster], top, ct));
    }

    public Task<bool> MergesCleanlyAsync(string sha, CancellationToken ct)
        => SucceedsAsync(["merge-tree", "--write-tree", originMaster, sha], ct);

    public async Task<string?> RemoteHeadAsync(string branch, CancellationToken ct)
    {
        var line = await ReadAsync(["ls-remote", "origin", $"refs/heads/{branch}"], ct);
        return line.Length == 0 ? null : line.Split('\t')[0];
    }

    public Task<bool> PushAsync(string branch, CancellationToken ct) => ShownAsync(["push", "--quiet", "--set-upstream", "origin", branch], ct);

    public async Task<string> MainCheckoutAsync(CancellationToken ct)
        => (await ReadAsync(["worktree", "list", "--porcelain"], ct)).Split('\n')[0]["worktree ".Length..];

    public async Task<IReadOnlyList<string>> WorktreeBranchesAsync(CancellationToken ct)
        => [.. Lines(await ReadAsync(["worktree", "list", "--porcelain"], ct))
            .Where(line => line.StartsWith("branch refs/heads/", StringComparison.Ordinal))
            .Select(line => line["branch refs/heads/".Length..])];

    public async Task<bool> RemoveWorktreeAsync(string mainCheckout, string worktree, CancellationToken ct)
        => await ShownAsync(await RunInAsync(mainCheckout, ["worktree", "remove", worktree], ct));

    public async Task<bool> DeleteBranchAsync(string mainCheckout, string branch, CancellationToken ct)
        => await ShownAsync(await RunInAsync(mainCheckout, ["branch", "--quiet", "-D", branch], ct));

    public async Task<bool> PruneAsync(string mainCheckout, CancellationToken ct)
        => await ShownAsync(await RunInAsync(mainCheckout, ["fetch", "--quiet", "--prune", "origin"], ct));

    /// <summary>
    /// The change reviewed again after <paramref name="sha"/>: each commit after it that is neither a merge nor on
    /// origin/master, and each merge after it that differs from git's own, as the main checkout's
    /// <c>scripts/merge-review.sh --resolved</c> tells, never the worktree's.
    /// </summary>
    /// <param name="sha">The reviewed commit.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="MergeReviewException">The script failed, after showing why.</exception>
    public async Task<ReviewedChange> ChangeSinceAsync(string sha, CancellationToken ct)
    {
        var commits = await CommitsAsync(["--reverse", "--no-merges", $"{sha}..HEAD", "--not", originMaster], ct);
        var script = Path.Combine(await MainCheckoutAsync(ct), "scripts", "merge-review.sh");
        var review = await runner.RunAsync(script, ["--resolved", sha], await TopLevelAsync(ct), ct);
        await log.WriteAsync(review.StandardError.AsMemory(), ct);
        if (review.ExitCode != 0)
            throw new MergeReviewException($"scripts/merge-review.sh --resolved failed: {review.StandardError.TrimEnd()}");
        var merges = new HashSet<string>(StringComparer.Ordinal);
        foreach (var merge in Lines(review.StandardOutput))
            merges.Add((await ReadAsync(["rev-parse", merge], ct)).TrimEnd());
        return new ReviewedChange(commits, [.. (await CommitsAsync(["--reverse", "--merges", $"{sha}..HEAD"], ct)).Where(merge => merges.Contains(merge.Sha))]);
    }

    public async Task<IReadOnlyList<Change>> ChangesAfterAsync(string sha, CancellationToken ct)
    {
        var change = await ChangeSinceAsync(sha, ct);
        var again = change.Commits.Concat(change.Merges).Select(commit => commit.Sha).ToHashSet();
        var changes = new List<Change>();
        foreach (var commit in (await CommitsAsync(["--reverse", $"{sha}..HEAD"], ct)).Where(commit => again.Contains(commit.Sha)))
        {
            var diff = await ReadAsync(["show", "--no-color", "--no-renames", "--no-ext-diff", "--format=", "--remerge-diff", commit.Sha], ct);
            changes.Add(new Change(commit.Short, commit.Subject, diff));
        }

        return changes;
    }

    private async Task<IReadOnlyList<ListedCommit>> CommitsAsync(IReadOnlyList<string> arguments, CancellationToken ct)
        => [.. Lines(await ReadAsync(["rev-list", "--format=%H %h %s", "--no-commit-header", .. arguments], ct))
            .Select(line => line.Split(' ', 3))
            .Select(commit => new ListedCommit(commit[0], commit[1], commit[2]))];

    private static string[] Lines(string output) => Split(output, '\n');

    private static string[] Split(string output, char separator) => output.Split(separator, StringSplitOptions.RemoveEmptyEntries);

    private async Task<ProcessResult> GitAsync(IReadOnlyList<string> arguments, CancellationToken ct)
        => await RunInAsync(await TopLevelAsync(ct), arguments, ct);

    private Task<ProcessResult> RunInAsync(string directory, IReadOnlyList<string> arguments, CancellationToken ct)
        => runner.RunAsync("git", ["-c", "core.quotePath=false", .. arguments], directory, ct);

    private async Task<bool> SucceedsAsync(IReadOnlyList<string> arguments, CancellationToken ct) => (await GitAsync(arguments, ct)).ExitCode == 0;

    private async Task<bool> ShownAsync(IReadOnlyList<string> arguments, CancellationToken ct) => await ShownAsync(await GitAsync(arguments, ct));

    private async Task<bool> ShownAsync(ProcessResult result)
    {
        await log.WriteAsync(result.StandardOutput.AsMemory(), CancellationToken.None);
        await log.WriteAsync(result.StandardError.AsMemory(), CancellationToken.None);
        return result.ExitCode == 0;
    }

    private async Task<string> ReadAsync(IReadOnlyList<string> arguments, CancellationToken ct)
        => await CheckedAsync(await TopLevelAsync(ct), arguments, ct);

    private async Task<string> CheckedAsync(string directory, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var result = await RunInAsync(directory, arguments, ct);
        return result.ExitCode == 0
            ? result.StandardOutput
            : throw new GitException($"git {arguments[0]} failed: {result.StandardError.TrimEnd()}");
    }
}

/// <summary>A git call that should not fail did; it stops the tool unless the tool handles it.</summary>
/// <param name="message">The command and what git printed.</param>
public class GitException(string message) : ToolStopException(message);

/// <summary><c>scripts/merge-review.sh --resolved</c> failed.</summary>
/// <param name="message">What it printed.</param>
public sealed class MergeReviewException(string message) : GitException(message);
