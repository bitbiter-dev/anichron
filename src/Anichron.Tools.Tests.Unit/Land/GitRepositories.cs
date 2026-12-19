using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Land;

/// <summary>
/// A bare origin whose master moved on since <see cref="Worktree"/>'s branch <c>feature</c> was pushed
/// from it, the worktree of the clone <see cref="Main"/>.
/// </summary>
internal sealed class GitRepositories : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("git-cli-");
    private readonly BoundedRunner runner = new();

    private GitRepositories()
    {
    }

    public string Origin => Path.Combine(root.FullName, "origin.git");

    public string Main => Path.Combine(root.FullName, "main");

    public string Worktree => Path.Combine(root.FullName, "wt");

    public string Other => Path.Combine(root.FullName, "other");

    public string Head0 { get; private set; } = "";

    public static async Task<GitRepositories> CreateAsync()
    {
        var repositories = new GitRepositories();
        await repositories.SetUpAsync();
        return repositories;
    }

    public void Dispose() => root.Delete(recursive: true);

    public async Task<string> GitAsync(string directory, params string[] arguments)
    {
        var result = await runner.RunAsync("git", arguments, directory, CancellationToken.None);
        return result.ExitCode == 0
            ? result.StandardOutput.TrimEnd()
            : throw new InvalidOperationException($"git {string.Join(' ', arguments)}: {result.StandardError}");
    }

    public async Task<string> CommitAsync(string directory, string file, string content, string message)
    {
        await File.WriteAllTextAsync(Path.Combine(directory, file), content);
        await GitAsync(directory, "add", "-A");
        await GitAsync(directory, "commit", "-q", "-m", message);
        return await GitAsync(directory, "rev-parse", "HEAD");
    }

    /// <summary>Writes <c>scripts/merge-review.sh</c> into the worktree, uncommitted.</summary>
    /// <param name="exitCode">What it exits with.</param>
    /// <param name="lines">What it prints on stdout after its arguments.</param>
    public async Task MergeReviewAsync(int exitCode, params string[] lines)
    {
        var scripts = Directory.CreateDirectory(Path.Combine(Worktree, "scripts"));
        var script = Path.Combine(scripts.FullName, "merge-review.sh");
        await File.WriteAllTextAsync(
            script,
            $"#!/bin/sh\necho \"args: $*\"\n{string.Concat(lines.Select(line => $"echo '{line}'\n"))}echo 'on stderr' >&2\nexit {exitCode}\n");
        await runner.RunAsync("chmod", ["+x", script], Worktree, CancellationToken.None);
    }

    /// <summary>
    /// Writes <c>scripts/merge-review.sh</c> into the main checkout, uncommitted: it exits 9 unless called with
    /// <c>--resolved</c>.
    /// </summary>
    /// <param name="exitCode">What it exits with.</param>
    /// <param name="merges">What it prints on stdout.</param>
    public async Task ResolvedReviewAsync(int exitCode, params string[] merges)
    {
        var scripts = Directory.CreateDirectory(Path.Combine(Main, "scripts"));
        var script = Path.Combine(scripts.FullName, "merge-review.sh");
        await File.WriteAllTextAsync(
            script,
            $"#!/bin/sh\n[ \"$1\" = --resolved ] || exit 9\n{string.Concat(merges.Select(merge => $"echo '{merge}'\n"))}echo 'on stderr' >&2\nexit {exitCode}\n");
        await runner.RunAsync("chmod", ["+x", script], Main, CancellationToken.None);
    }

    private async Task SetUpAsync()
    {
        await GitAsync(root.FullName, "init", "-q", "--bare", "-b", "master", Origin);
        await CloneAsync(Main);
        await File.WriteAllTextAsync(Path.Combine(Main, ".gitignore"), "bin/\n");
        await CommitAsync(Main, "shared.txt", "one\n", "base");
        await GitAsync(Main, "push", "-q", "origin", "HEAD:master");
        await GitAsync(Main, "worktree", "add", "-q", Worktree, "-b", "feature");
        Head0 = await CommitAsync(Worktree, "feature.txt", "feature\n", "feature");
        await GitAsync(Worktree, "push", "-q", "origin", "feature");
        Directory.CreateDirectory(Path.Combine(Worktree, "bin"));
        await File.WriteAllTextAsync(Path.Combine(Worktree, "bin", "out"), "built");

        await CloneAsync(Other);
        await CommitAsync(Other, "master.txt", "master\n", "master moved");
        await GitAsync(Other, "push", "-q", "origin", "HEAD:master");
    }

    private async Task CloneAsync(string directory)
    {
        await GitAsync(root.FullName, "clone", "-q", Origin, directory);
        await GitAsync(directory, "config", "user.name", "mira");
        await GitAsync(directory, "config", "user.email", "mira@example.org");
        await GitAsync(directory, "config", "commit.gpgsign", "false");
    }
}
