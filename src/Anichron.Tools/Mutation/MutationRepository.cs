using Anichron.Tools.Processes;

namespace Anichron.Tools.Mutation;

/// <summary>The git reads a mutation plan makes, at the top of the repository <paramref name="root"/>.</summary>
/// <param name="runner">Starts git.</param>
/// <param name="root">The repository's top level.</param>
internal sealed class MutationRepository(IProcessRunner runner, string root)
{
    public string Root => root;

    /// <summary>The repository <paramref name="directory"/> is in.</summary>
    /// <param name="runner">Starts git.</param>
    /// <param name="directory">Where to look from.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="MutationStopException">It is in none.</exception>
    public static async Task<MutationRepository> OfAsync(IProcessRunner runner, string directory, CancellationToken ct)
    {
        var result = await runner.RunAsync("git", ["rev-parse", "--show-toplevel"], directory, ct);
        return result.ExitCode == 0
            ? new MutationRepository(runner, result.StandardOutput.TrimEnd('\n'))
            : throw new MutationStopException($"not in a git repository: {directory}", 2);
    }

    public async Task<string?> MergeBaseAsync(string baseRef, CancellationToken ct)
    {
        var result = await GitAsync(["merge-base", baseRef, "HEAD"], ct);
        return result.ExitCode == 0 ? result.StandardOutput.TrimEnd('\n') : null;
    }

    /// <summary>
    /// The paths matching <paramref name="pathspecs"/> that differ from <paramref name="mergeBase"/>, committed or not,
    /// or are untracked, sorted.
    /// </summary>
    /// <param name="mergeBase">The commit compared with.</param>
    /// <param name="pathspecs">What git compares, exclusions included.</param>
    /// <param name="deleted">Whether a deleted path counts.</param>
    /// <param name="ct">A signal.</param>
    public async Task<IReadOnlyList<string>> ChangedAsync(
        string mergeBase, IReadOnlyList<string> pathspecs, bool deleted, CancellationToken ct)
    {
        string[] filter = deleted ? [] : ["--diff-filter=d"];
        var diff = await ReadAsync(["diff", "-z", "--name-only", "--no-renames", .. filter, mergeBase, "--", .. pathspecs], ct);
        var untracked = await ReadAsync(["ls-files", "-z", "--others", "--exclude-standard", "--", .. pathspecs], ct);
        return [.. diff.Concat(untracked).Distinct().Order(StringComparer.Ordinal)];
    }

    /// <summary>The file <paramref name="path"/> at <paramref name="commit"/>, or <c>null</c> when it has none.</summary>
    /// <param name="commit">The commit.</param>
    /// <param name="path">Relative to the top level.</param>
    /// <param name="ct">A signal.</param>
    public async Task<string?> ShowAsync(string commit, string path, CancellationToken ct)
    {
        var result = await GitAsync(["show", $"{commit}:{path}"], ct);
        return result.ExitCode == 0 ? result.StandardOutput : null;
    }

    private Task<ProcessResult> GitAsync(IReadOnlyList<string> arguments, CancellationToken ct)
        => runner.RunAsync("git", arguments, root, ct);

    private async Task<string[]> ReadAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var result = await GitAsync(arguments, ct);
        return result.ExitCode == 0
            ? result.StandardOutput.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            : throw new MutationStopException($"git {arguments[0]} failed: {result.StandardError.TrimEnd()}", 2);
    }
}
