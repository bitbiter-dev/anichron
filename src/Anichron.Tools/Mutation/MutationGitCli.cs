using Anichron.Tools.Processes;

namespace Anichron.Tools.Mutation;

/// <summary>Runs git at the top level of the repository <paramref name="workingDirectory"/> is in.</summary>
/// <param name="runner">Starts git.</param>
/// <param name="workingDirectory">A directory in the repository.</param>
internal sealed class MutationGitCli(IProcessRunner runner, string workingDirectory) : IMutationGit
{
    private string? root;

    public async Task<string> TopLevelAsync(CancellationToken ct)
    {
        if (root is null)
        {
            var result = await runner.RunAsync("git", ["rev-parse", "--show-toplevel"], workingDirectory, ct);
            root = result.ExitCode == 0
                ? result.StandardOutput.TrimEnd('\n')
                : throw new MutationStopException($"not in a git repository: {workingDirectory}", 2);
        }

        return root;
    }

    public async Task<string?> MergeBaseAsync(string baseRef, CancellationToken ct)
    {
        var result = await GitAsync(["merge-base", baseRef, "HEAD"], ct);
        return result.ExitCode == 0 ? result.StandardOutput.TrimEnd('\n') : null;
    }

    public async Task<IReadOnlyList<string>> ChangedAsync(
        string mergeBase, IReadOnlyList<string> pathspecs, bool deleted, CancellationToken ct)
    {
        string[] filter = deleted ? [] : ["--diff-filter=d"];
        var diff = await ReadAsync(["diff", "-z", "--name-only", "--no-renames", .. filter, mergeBase, "--", .. pathspecs], ct);
        var untracked = await ReadAsync(["ls-files", "-z", "--others", "--exclude-standard", "--", .. pathspecs], ct);
        return [.. diff.Union(untracked).Order(StringComparer.Ordinal)];
    }

    public async Task<string?> ShowAsync(string commit, string path, CancellationToken ct)
    {
        var result = await GitAsync(["show", $"{commit}:{path}"], ct);
        return result.ExitCode == 0 ? result.StandardOutput : null;
    }

    private async Task<ProcessResult> GitAsync(IReadOnlyList<string> arguments, CancellationToken ct)
        => await runner.RunAsync("git", arguments, await TopLevelAsync(ct), ct);

    private async Task<string[]> ReadAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        var result = await GitAsync(arguments, ct);
        return result.ExitCode == 0
            ? result.StandardOutput.Split('\0', StringSplitOptions.RemoveEmptyEntries)
            : throw new MutationStopException($"git {arguments[0]} failed: {result.StandardError.TrimEnd()}", 2);
    }
}
