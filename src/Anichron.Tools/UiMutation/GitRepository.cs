using Anichron.Tools.Processes;
using System.Globalization;

namespace Anichron.Tools.UiMutation;

/// <summary>Runs git for the checkout <paramref name="workingDirectory"/> is in.</summary>
/// <param name="runner">Starts the processes.</param>
/// <param name="workingDirectory">A directory in the checkout.</param>
internal sealed class GitRepository(IProcessRunner runner, string workingDirectory) : IRepository
{
    private string? root;

    public async Task<string> RootAsync()
        => root ??= (await ReadAsync(workingDirectory, ["rev-parse", "--show-toplevel"])).TrimEnd();

    public async Task<string?> MergeBaseAsync(string reference)
    {
        var result = await GitAsync(["merge-base", reference, "HEAD"]);
        return result.ExitCode == 0 ? result.StandardOutput.TrimEnd() : null;
    }

    public async Task<IReadOnlyList<string>> ChangedSinceAsync(string commit, IReadOnlyList<string> paths)
    {
        var changed = await ReadAsync(["diff", "--name-only", commit, "--", .. paths]);
        var untracked = await ReadAsync(["ls-files", "--others", "--exclude-standard", "--", .. paths]);
        return [.. Lines(changed + untracked).Distinct().Order(StringComparer.Ordinal)];
    }

    public async Task<bool> HasCommitAsync(string sha)
        => (await GitAsync(["cat-file", "-e", $"{sha}^{{commit}}"])).ExitCode == 0;

    public async Task<string> FingerprintAsync(string commit, IReadOnlyList<string> paths, IReadOnlyList<string> appended)
    {
        using var scratch = new ScratchDirectory();
        var entries = Path.Combine(scratch.Path, "entries");
        await File.WriteAllTextAsync(entries, await ReadAsync(["ls-tree", commit, "--", .. paths]) + string.Concat(appended.Select(line => $"{line}\n")));
        return (await ReadAsync(["hash-object", "--no-filters", entries])).TrimEnd();
    }

    public async Task<string?> ShowAsync(string commit, string path)
    {
        var result = await GitAsync(["show", $"{commit}:{path}"]);
        return result.ExitCode == 0 ? result.StandardOutput : null;
    }

    public async Task<string?> WorkingTextAsync(string path)
    {
        var file = Path.Combine(await RootAsync(), path);
        return File.Exists(file) ? await File.ReadAllTextAsync(file) : null;
    }

    public async Task<bool> IsDirtyAsync(IReadOnlyList<string> paths)
        => (await ReadAsync(["status", "--porcelain", "--", .. paths])).Length > 0;

    public async Task<string> HeadAsync() => (await ReadAsync(["rev-parse", "HEAD"])).TrimEnd();

    public async Task<string> HeadTreeAsync() => (await ReadAsync(["rev-parse", "HEAD^{tree}"])).TrimEnd();

    public async Task<bool> HasParentAsync() => (await GitAsync(["rev-parse", "-q", "--verify", "HEAD^"])).ExitCode == 0;

    public async Task<bool> IsAncestorOfHeadAsync(string sha)
        => (await GitAsync(["merge-base", "--is-ancestor", sha, "HEAD"])).ExitCode == 0;

    public async Task<int> DepthAsync(string sha)
        => int.Parse(await ReadAsync(["rev-list", "--count", sha]), CultureInfo.InvariantCulture);

    public async Task<bool> DiffersAsync(string from, string to, IReadOnlyList<string> paths)
        => (await GitAsync(["diff", "--quiet", from, to, "--", .. paths])).ExitCode != 0;

    public async Task<IReadOnlyList<string>> TrackedAsync(string path) => Lines(await ReadAsync(["ls-files", "--", path]));

    public async Task<string> DiffFilesAsync(string before, string after)
    {
        var result = await GitAsync(
            ["diff", "--no-index", "--no-color", "--no-ext-diff", "-U0", "--ignore-cr-at-eol", before, after]);
        return result.ExitCode <= 1
            ? result.StandardOutput
            : throw new UiMutationStopException($"cannot diff {after}: {result.StandardError.TrimEnd()}");
    }

    private static string[] Lines(string text) => text.Split('\n', StringSplitOptions.RemoveEmptyEntries);

    private async Task<ProcessResult> GitAsync(IReadOnlyList<string> arguments)
        => await runner.RunAsync("git", arguments, await RootAsync(), CancellationToken.None);

    private async Task<string> ReadAsync(IReadOnlyList<string> arguments)
        => Checked(arguments, await GitAsync(arguments));

    private async Task<string> ReadAsync(string directory, IReadOnlyList<string> arguments)
        => Checked(arguments, await runner.RunAsync("git", arguments, directory, CancellationToken.None));

    private static string Checked(IReadOnlyList<string> arguments, ProcessResult result)
        => result.ExitCode == 0
            ? result.StandardOutput
            : throw new UiMutationStopException($"git {string.Join(' ', arguments)}: {result.StandardError.TrimEnd()}");
}
