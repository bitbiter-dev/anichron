using Anichron.Tools.Processes;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Anichron.Tools;

/// <summary>A commit, as git lists it.</summary>
/// <param name="Sha">Its full sha.</param>
/// <param name="Short">Its short sha.</param>
/// <param name="Subject">Its subject line.</param>
internal sealed record ListedCommit(string Sha, string Short, string Subject);

/// <summary>What is reviewed again after a reviewed commit (<see cref="GitCli.ChangeSinceAsync"/>).</summary>
/// <param name="Commits">The commits that are neither merges nor on origin/master, oldest first.</param>
/// <param name="Merges">The merges that differ from git's own, oldest first.</param>
internal sealed record ReviewedChange(IReadOnlyList<ListedCommit> Commits, IReadOnlyList<ListedCommit> Merges);

/// <summary>
/// Typed git calls that name no tool; each tool's adapter builds its port on them. Git runs
/// at the top level of the checkout <paramref name="workingDirectory"/> is in, with <c>core.quotePath=false</c>, so
/// paths are relative to it and never quoted. A call that should not fail throws <see cref="GitException"/>; what a
/// change, a push or a script prints goes to <paramref name="log"/>.
/// </summary>
/// <param name="runner">Starts git and the scripts.</param>
/// <param name="workingDirectory">A directory in the checkout.</param>
/// <param name="log">Where git's and the scripts' messages go.</param>
/// <param name="limit">How long a call on origin may take before it is ended and counts as failed; <c>null</c> for as long as it takes.</param>
internal sealed class GitCli(IProcessRunner runner, string workingDirectory, TextWriter log, CallLimit? limit = null)
{
    /// <summary>What names the master this checkout last fetched.</summary>
    public const string OriginMaster = "origin/master";

    private string? root;

    public async Task<string> TopLevelAsync(CancellationToken ct)
        => root ??= (await CheckedAsync(workingDirectory, ["rev-parse", "--show-toplevel"], ct)).TrimEnd('\n');

    /// <summary>The git directory every worktree of the checkout shares, an absolute path.</summary>
    /// <param name="ct">A signal.</param>
    public async Task<string> CommonDirectoryAsync(CancellationToken ct)
        => (await ReadAsync(["rev-parse", "--path-format=absolute", "--git-common-dir"], ct)).TrimEnd('\n');

    /// <summary>The checkout's own git directory, an absolute path, which goes with a removed worktree.</summary>
    /// <param name="ct">A signal.</param>
    public async Task<string> DirectoryAsync(CancellationToken ct)
        => (await ReadAsync(["rev-parse", "--absolute-git-dir"], ct)).TrimEnd('\n');

    /// <summary>What the git config says for <paramref name="name"/>, or <c>null</c> when it is unset.</summary>
    /// <param name="name">The setting.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="GitException">The config cannot be read.</exception>
    public async Task<string?> SettingAsync(string name, CancellationToken ct)
        => await GitAsync(["config", "--get", name], ct) switch
        {
            { ExitCode: 0 } result => result.StandardOutput.TrimEnd('\n'),
            { ExitCode: 1 } => null,
            var result => throw new GitException($"git config failed: {result.StandardError.TrimEnd()}"),
        };

    /// <summary>Sets <paramref name="name"/> in the git config, which every worktree shares, and returns what git said against it.</summary>
    /// <param name="name">The setting.</param>
    /// <param name="value">Its value.</param>
    /// <param name="ct">A signal.</param>
    public async Task<string> SetAsync(string name, string value, CancellationToken ct)
        => (await GitAsync(["config", name, value], ct)).StandardError.TrimEnd();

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

    public Task<bool> IsAncestorOfHeadAsync(string sha, CancellationToken ct) => IsAncestorAsync(sha, "HEAD", ct);

    /// <summary>Whether <paramref name="revision"/> has <paramref name="sha"/>; <c>false</c> too when git knows either not.</summary>
    /// <param name="sha">The commit looked for.</param>
    /// <param name="revision">The commit whose history is searched.</param>
    /// <param name="ct">A signal.</param>
    public Task<bool> IsAncestorAsync(string sha, string revision, CancellationToken ct) => SucceedsAsync(["merge-base", "--is-ancestor", sha, revision], ct);

    /// <summary>The full sha of the commit <paramref name="revision"/> names, or <c>null</c>.</summary>
    /// <param name="revision">The revision.</param>
    /// <param name="ct">A signal.</param>
    public async Task<string?> ResolveAsync(string revision, CancellationToken ct)
    {
        var result = await GitAsync(["rev-parse", "--verify", "--quiet", "--end-of-options", $"{revision}^{{commit}}"], ct);
        return result.ExitCode == 0 ? result.StandardOutput.TrimEnd() : null;
    }

    public async Task<int> DepthAsync(string sha, CancellationToken ct)
        => int.Parse(await ReadAsync(["rev-list", "--count", sha], ct), CultureInfo.InvariantCulture);

    public async Task<int?> CommitsBehindMasterAsync(string revision, CancellationToken ct)
    {
        var result = await GitAsync(["rev-list", "--count", $"{revision}..{OriginMaster}"], ct);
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

    /// <summary>The files of the working tree under <paramref name="pathspecs"/>, in order, without those git ignores.</summary>
    /// <param name="pathspecs">The files.</param>
    /// <param name="ct">A signal.</param>
    public async Task<IReadOnlyList<string>> WorkingFilesAsync(IReadOnlyList<string> pathspecs, CancellationToken ct)
    {
        var top = await TopLevelAsync(ct);
        var listed = Split(await ReadAsync(["ls-files", "-z", "--cached", "--others", "--exclude-standard", "--", .. pathspecs], ct), '\0');
        return [.. new SortedSet<string>(listed, StringComparer.Ordinal).Where(file => File.Exists(Path.Combine(top, file)))];
    }

    public async Task<IReadOnlyList<string>> ListAsync(string revision, string directory, CancellationToken ct)
        => Lines(await ReadAsync(["ls-tree", "-r", "--name-only", revision, "--", directory], ct));

    public Task<IReadOnlyList<string>> TrackedAsync(string path, CancellationToken ct) => TrackedAsync([path], ct);

    public async Task<IReadOnlyList<string>> TrackedAsync(IReadOnlyList<string> pathspecs, CancellationToken ct)
        => Lines(await ReadAsync(["ls-files", "--", .. pathspecs], ct));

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

    /// <summary>
    /// A hash of the working tree's files under <paramref name="pathspecs"/>, their paths and content, then
    /// <paramref name="appended"/>. Files git ignores are left out; committing a change does not alter it.
    /// </summary>
    /// <param name="pathspecs">The files.</param>
    /// <param name="appended">Lines hashed after them.</param>
    /// <param name="ct">A signal.</param>
    public async Task<string> WorkingFingerprintAsync(IReadOnlyList<string> pathspecs, IReadOnlyList<string> appended, CancellationToken ct)
    {
        var top = await TopLevelAsync(ct);
        var entries = new List<string>();
        foreach (var file in await WorkingFilesAsync(pathspecs, ct))
            entries.Add($"{file} {Hash(await File.ReadAllBytesAsync(Path.Combine(top, file), ct))}");
        return Hash(Encoding.UTF8.GetBytes(string.Join('\n', [.. entries, .. appended])))[..16];
    }

    public Task<bool> FetchMasterAsync(CancellationToken ct) => ShownByOriginAsync(["fetch", "--quiet", "origin", "master"], ct);

    /// <summary>Merges origin/master, and aborts a merge that failed or that a signal stopped.</summary>
    /// <param name="ct">A signal, on which git itself removes its lock files.</param>
    public async Task<bool> MergeMasterAsync(CancellationToken ct)
    {
        var merged = false;
        try
        {
            merged = await runner.RunUntilItStopsAsync("git", WithPlainPaths(["merge", "--quiet", "--no-edit", OriginMaster]), await TopLevelAsync(ct), new Dictionary<string, string>(), log, ct) == 0;
            return merged;
        }
        finally
        {
            if (!merged)
                await GitAsync(["merge", "--abort"], CancellationToken.None);
        }
    }

    public async Task<bool> MergesReviewedAsync(CancellationToken ct)
    {
        var top = await TopLevelAsync(ct);
        return await ShownAsync(await runner.RunAsync(Path.Combine(top, "scripts", "merge-review.sh"), ["--check", OriginMaster], top, ct));
    }

    public async Task<string?> RemoteHeadAsync(string branch, CancellationToken ct)
    {
        var line = await ReadFromOriginAsync(["ls-remote", "origin", $"refs/heads/{branch}"], ct);
        return line.Length == 0 ? null : line.Split('\t')[0];
    }

    public Task<bool> PushAsync(string branch, CancellationToken ct) => ShownByOriginAsync(["push", "--quiet", "--set-upstream", "origin", branch], ct);

    /// <summary>Whether <paramref name="sha"/> is on origin/master.</summary>
    /// <param name="sha">The commit.</param>
    /// <param name="ct">A signal.</param>
    public Task<bool> IsOnMasterAsync(string sha, CancellationToken ct) => IsAncestorAsync(sha, OriginMaster, ct);

    /// <summary>origin/master's last commits, newest first.</summary>
    /// <param name="count">At most how many.</param>
    /// <param name="ct">A signal.</param>
    public Task<IReadOnlyList<ListedCommit>> MasterCommitsAsync(int count, CancellationToken ct)
        => CommitsAsync(["--first-parent", $"--max-count={count.ToString(CultureInfo.InvariantCulture)}", OriginMaster], ct);

    /// <summary>origin's tags that match <paramref name="pattern"/>, each with the commit it tags.</summary>
    /// <param name="pattern">Such as <c>v*</c>.</param>
    /// <param name="ct">A signal.</param>
    public async Task<IReadOnlyDictionary<string, string>> RemoteTagsAsync(string pattern, CancellationToken ct)
    {
        var tags = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (name, sha) in await RemoteRefsAsync($"refs/tags/{pattern}", ct))
            tags[name["refs/tags/".Length..].Replace("^{}", "", StringComparison.Ordinal)] = sha;

        return tags;
    }

    /// <summary>origin's refs that match <paramref name="pattern"/>, each with its commit.</summary>
    /// <param name="pattern">Such as <c>refs/arch-review/*</c>.</param>
    /// <param name="ct">A signal.</param>
    public async Task<IReadOnlyDictionary<string, string>> RemoteRefsAsync(string pattern, CancellationToken ct)
        => Lines(await ReadFromOriginAsync(["ls-remote", "origin", pattern], ct))
            .Select(line => line.Split('\t'))
            .ToDictionary(line => line[1], line => line[0], StringComparer.Ordinal);

    /// <summary>Fetches origin's <paramref name="tag"/> over the checkout's own.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="ct">A signal.</param>
    public Task<bool> FetchTagAsync(string tag, CancellationToken ct)
        => ShownByOriginAsync(["fetch", "--quiet", "--no-tags", "origin", $"+refs/tags/{tag}:refs/tags/{tag}"], ct);

    /// <summary>What <paramref name="paths"/> changed from one commit to another.</summary>
    /// <param name="from">The first commit or tag.</param>
    /// <param name="to">The second.</param>
    /// <param name="paths">The files, from the top level.</param>
    /// <param name="coloured">Whether git colours it.</param>
    /// <param name="ct">A signal.</param>
    public Task<string> DiffPathsAsync(string from, string to, IReadOnlyList<string> paths, bool coloured, CancellationToken ct)
        => ReadAsync(["diff", coloured ? "--color=always" : "--color=never", "--no-renames", "--no-ext-diff", from, to, "--", .. paths], ct);

    /// <summary>
    /// Signs <paramref name="tag"/> on <paramref name="commit"/> with an SSH key, over the checkout's own tag of that name.
    /// It runs attached to the terminal, where the key asks for its PIN and touch.
    /// </summary>
    /// <param name="tag">The tag, and its message.</param>
    /// <param name="commit">The commit.</param>
    /// <param name="publicKey">The key's <c>.pub</c> file.</param>
    /// <param name="program">The <c>ssh-keygen</c> that signs.</param>
    /// <param name="environment">Variables it is given.</param>
    /// <param name="ct">A signal.</param>
    public async Task<bool> SignTagAsync(
        string tag, string commit, string publicKey, string program, IReadOnlyDictionary<string, string> environment, CancellationToken ct)
        => await runner.RunAttachedAsync(
            "git",
            [
                "-c", "gpg.format=ssh", "-c", $"gpg.ssh.program={program}", "-c", $"user.signingKey={publicKey}",
                "tag", "--force", "--sign", "--message", tag, tag, commit,
            ],
            await TopLevelAsync(ct),
            environment,
            ct) == 0;

    /// <summary>Deletes the checkout's own <paramref name="tag"/>, not origin's.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="ct">A signal.</param>
    public Task<bool> DeleteTagAsync(string tag, CancellationToken ct) => ShownAsync(["tag", "--delete", tag], ct);

    /// <summary>Pushes <paramref name="tag"/>. What git prints is shown only when that fails: GitHub tells every admin that they bypassed the tag ruleset.</summary>
    /// <param name="tag">The tag.</param>
    /// <param name="ct">A signal.</param>
    public async Task<bool> PushTagAsync(string tag, CancellationToken ct)
    {
        var result = await OnOriginAsync(await TopLevelAsync(ct), ["push", "--quiet", "origin", $"refs/tags/{tag}:refs/tags/{tag}"], ct);
        return result.ExitCode == 0 || await ShownAsync(result);
    }

    /// <summary>Pushes <paramref name="commit"/> as <paramref name="reference"/>.</summary>
    /// <param name="commit">The commit.</param>
    /// <param name="reference">The full ref name.</param>
    /// <param name="ct">A signal.</param>
    public Task<bool> PushRefAsync(string commit, string reference, CancellationToken ct)
        => ShownByOriginAsync(["push", "--quiet", "origin", $"{commit}:{reference}"], ct);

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
        => await ShownAsync(await OnOriginAsync(mainCheckout, ["fetch", "--quiet", "--prune", "origin"], ct));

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
        var commits = await CommitsAsync(["--reverse", "--no-merges", $"{sha}..HEAD", "--not", OriginMaster], ct);
        var script = Path.Combine(await MainCheckoutAsync(ct), "scripts", "merge-review.sh");
        var review = await runner.RunAsync(script, ["--resolved", sha], await TopLevelAsync(ct), ct);
        await log.WriteAsync(review.StandardError.AsMemory(), ct);
        if (review.ExitCode != 0)
            throw new MergeReviewException("scripts/merge-review.sh --resolved failed (above)");
        var merges = new HashSet<string>(StringComparer.Ordinal);
        foreach (var merge in Lines(review.StandardOutput))
            merges.Add((await ReadAsync(["rev-parse", merge], ct)).TrimEnd());
        return new ReviewedChange(commits, [.. (await CommitsAsync(["--reverse", "--merges", $"{sha}..HEAD"], ct)).Where(merge => merges.Contains(merge.Sha))]);
    }

    /// <summary>The commits after <paramref name="sha"/> up to HEAD, oldest first, merges included.</summary>
    /// <param name="sha">The commit.</param>
    /// <param name="ct">A signal.</param>
    public Task<IReadOnlyList<ListedCommit>> CommitsAfterAsync(string sha, CancellationToken ct) => CommitsAsync(["--reverse", $"{sha}..HEAD"], ct);

    /// <summary>What <paramref name="sha"/> changed, without renames; a merge's is its remerge-diff.</summary>
    /// <param name="sha">The commit.</param>
    /// <param name="ct">A signal.</param>
    public Task<string> CommitDiffAsync(string sha, CancellationToken ct)
        => ReadAsync(["show", "--no-color", "--no-renames", "--no-ext-diff", "--format=", "--remerge-diff", sha], ct);

    private async Task<IReadOnlyList<ListedCommit>> CommitsAsync(IReadOnlyList<string> arguments, CancellationToken ct)
        => [.. Lines(await ReadAsync(["rev-list", "--format=%H %h %s", "--no-commit-header", .. arguments], ct))
            .Select(line => line.Split(' ', 3))
            .Select(commit => new ListedCommit(commit[0], commit[1], commit[2]))];

    private static string Hash(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    private static string[] Lines(string output) => Split(output, '\n');

    private static string[] Split(string output, char separator) => output.Split(separator, StringSplitOptions.RemoveEmptyEntries);

    private async Task<ProcessResult> GitAsync(IReadOnlyList<string> arguments, CancellationToken ct)
        => await RunInAsync(await TopLevelAsync(ct), arguments, ct);

    private Task<ProcessResult> RunInAsync(string directory, IReadOnlyList<string> arguments, CancellationToken ct)
        => runner.RunAsync("git", WithPlainPaths(arguments), directory, ct);

    private static string[] WithPlainPaths(IReadOnlyList<string> arguments) => ["-c", "core.quotePath=false", .. arguments];

    /// <summary>A call on origin; past the limit, one that failed.</summary>
    /// <param name="directory">Where git runs.</param>
    /// <param name="arguments">The call.</param>
    /// <param name="ct">A signal.</param>
    private Task<ProcessResult> OnOriginAsync(string directory, IReadOnlyList<string> arguments, CancellationToken ct)
        => CallLimit.RunAsync(
            limit, token => RunInAsync(directory, arguments, token), late => new ProcessResult(1, "", $"git {arguments[0]}: {late}\n"), ct);

    private async Task<bool> SucceedsAsync(IReadOnlyList<string> arguments, CancellationToken ct) => (await GitAsync(arguments, ct)).ExitCode == 0;

    private async Task<bool> ShownAsync(IReadOnlyList<string> arguments, CancellationToken ct) => await ShownAsync(await GitAsync(arguments, ct));

    private async Task<bool> ShownAsync(ProcessResult result)
    {
        await log.WriteAsync(result.StandardOutput.AsMemory(), CancellationToken.None);
        await log.WriteAsync(result.StandardError.AsMemory(), CancellationToken.None);
        return result.ExitCode == 0;
    }

    private async Task<bool> ShownByOriginAsync(IReadOnlyList<string> arguments, CancellationToken ct)
        => await ShownAsync(await OnOriginAsync(await TopLevelAsync(ct), arguments, ct));

    private async Task<string> ReadAsync(IReadOnlyList<string> arguments, CancellationToken ct)
        => await CheckedAsync(await TopLevelAsync(ct), arguments, ct);

    private async Task<string> ReadFromOriginAsync(IReadOnlyList<string> arguments, CancellationToken ct)
        => OutputOf(await OnOriginAsync(await TopLevelAsync(ct), arguments, ct), arguments);

    private async Task<string> CheckedAsync(string directory, IReadOnlyList<string> arguments, CancellationToken ct)
        => OutputOf(await RunInAsync(directory, arguments, ct), arguments);

    private static string OutputOf(ProcessResult result, IReadOnlyList<string> arguments)
        => result.ExitCode == 0
            ? result.StandardOutput
            : throw new GitException($"git {arguments[0]} failed: {result.StandardError.TrimEnd()}");
}

/// <summary>A git call that should not fail did; it stops the tool unless the tool handles it.</summary>
/// <param name="message">The command and what git printed.</param>
public class GitException(string message) : ToolStopException(message);

/// <summary><c>scripts/merge-review.sh --resolved</c> failed.</summary>
/// <param name="message">What it printed.</param>
public sealed class MergeReviewException(string message) : GitException(message);
