using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit;

/// <summary>
/// A bare origin whose master moved on since <see cref="Worktree"/>'s branch <c>feature</c> was pushed
/// from it, the worktree of the clone <see cref="Main"/>.
/// </summary>
internal sealed class GitRepositories : IAsyncDisposable
{
    private readonly ScratchDirectory root = new(Path.GetTempPath(), "git-cli-");

    private GitRepositories()
    {
    }

    /// <summary>Runs processes in them; what still runs is stopped before they are deleted.</summary>
    public BoundedRunner Runner { get; } = new();

    public string Origin => Path.Combine(root.Path, "origin.git");

    public string Main => Path.Combine(root.Path, "main");

    public string Worktree => Path.Combine(root.Path, "wt");

    public string Other => Path.Combine(root.Path, "other");

    public string Head0 { get; private set; } = "";

    public static async Task<GitRepositories> CreateAsync()
    {
        var repositories = new GitRepositories();
        try
        {
            await repositories.SetUpAsync();
            return repositories;
        }
        catch
        {
            await repositories.DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await Runner.DisposeAsync();
        root.Dispose();
    }

    /// <summary>Whether <paramref name="path"/> lies in these repositories' temporary directory.</summary>
    /// <param name="path">A path a test or the code under test named.</param>
    public bool Within(string path)
        => path.Length > 0 && Path.GetFullPath(path).Split(Path.DirectorySeparatorChar).Contains(Path.GetFileName(root.Path), StringComparer.Ordinal);

    public async Task<string> GitAsync(string directory, params string[] arguments)
    {
        if (!Within(directory))
            throw new InvalidOperationException($"git {string.Join(' ', arguments)} would run outside the test's repositories, in '{directory}'");
        var result = await Runner.RunAsync("git", arguments, directory, CancellationToken.None);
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

    /// <summary>Runs git in <see cref="Worktree"/>.</summary>
    /// <param name="arguments">Its arguments.</param>
    public Task<string> WorktreeGitAsync(params string[] arguments) => GitAsync(Worktree, arguments);

    /// <summary>Writes <paramref name="path"/> in <see cref="Worktree"/>, its folders included.</summary>
    /// <param name="path">Relative to the worktree.</param>
    /// <param name="content">The text.</param>
    public void Write(string path, string content)
    {
        var file = Path.Combine(Worktree, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    /// <summary>Commits everything in <see cref="Worktree"/>; its sha.</summary>
    /// <param name="message">The subject.</param>
    public async Task<string> CommitAllAsync(string message)
    {
        await GitAsync(Worktree, "add", "-A");
        await GitAsync(Worktree, "commit", "-q", "-m", message);
        return await GitAsync(Worktree, "rev-parse", "HEAD");
    }

    /// <summary>
    /// Commits a tool's settings, its package file, a source file, a <c>.gitignore</c> and a README in
    /// <see cref="Worktree"/> as <c>First</c>, then a change to the source file as <c>Second</c>.
    /// </summary>
    /// <param name="folder">The tool's folder, from the top level.</param>
    /// <param name="settings">Its settings file's name.</param>
    public async Task<(string First, string Second)> CommitTwiceAsync(string folder = "src/Tool", string settings = "tool.json")
    {
        Write($"{folder}/{settings}", "{}\n");
        Write($"{folder}/package.json", "{}\n");
        Write($"{folder}/src/a.ts", "export const a = 1;\n");
        Write($"{folder}/.gitignore", "reports/\n");
        Write("README.md", "readme\n");
        var first = await CommitAllAsync("first");
        Write($"{folder}/src/a.ts", "export const a = 2;\n");
        return (first, await CommitAllAsync("second"));
    }

    /// <summary>
    /// Writes <see cref="Main"/>'s <c>scripts/merge-review.sh</c>, which exits <c>9</c> unless asked
    /// <c>--resolved <see cref="Head0"/></c>.
    /// </summary>
    /// <param name="exitCode">What it exits with.</param>
    /// <param name="merges">What it prints on stdout, before <c>on stderr</c> on stderr.</param>
    public async Task ResolvedReviewAsync(int exitCode, params string[] merges)
    {
        var scripts = Directory.CreateDirectory(Path.Combine(Main, "scripts"));
        var script = Path.Combine(scripts.FullName, "merge-review.sh");
        await File.WriteAllTextAsync(
            script,
            $"#!/bin/sh\n[ \"$1 $2\" = '--resolved {Head0}' ] || exit 9\n{string.Concat(merges.Select(merge => $"echo '{merge}'\n"))}echo 'on stderr' >&2\nexit {exitCode}\n");
        await Runner.RunAsync("chmod", ["+x", script], Main, CancellationToken.None);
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
        await Runner.RunAsync("chmod", ["+x", script], Worktree, CancellationToken.None);
    }

    private async Task SetUpAsync()
    {
        await GitAsync(root.Path, "init", "-q", "--bare", "-b", "master", Origin);
        await GitAsync(Origin, "config", "receive.autogc", "false");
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
        await GitAsync(root.Path, "clone", "-q", Origin, directory);
        await GitAsync(directory, "config", "user.name", "mira");
        await GitAsync(directory, "config", "user.email", "mira@example.org");
        await GitAsync(directory, "config", "commit.gpgsign", "false");
        await GitAsync(directory, "config", "maintenance.auto", "false");
    }
}
