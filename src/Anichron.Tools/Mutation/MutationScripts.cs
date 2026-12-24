using Anichron.Tools.Processes;

namespace Anichron.Tools.Mutation;

/// <summary>The repository's own scripts <see cref="MutationChanged"/> runs, from the checkout at a top level it names.</summary>
internal interface IMutationScripts
{
    /// <summary>The csproj paths, relative to <c>src/</c>, that <c>scripts/mutation-targets.sh</c> lists.</summary>
    /// <param name="root">The checkout's top level.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">The script failed, exit code 2.</exception>
    Task<IReadOnlyList<string>> TargetsAsync(string root, CancellationToken ct);

    /// <summary>Runs unit tests under the heavy lock (<c>scripts/with-lock.sh</c>) on this process's output; their exit code.</summary>
    /// <param name="root">The checkout's top level.</param>
    /// <param name="project">The folder of the project whose own tests run; <c>null</c> for the whole suite.</param>
    /// <param name="ct">A signal.</param>
    Task<int> UnitTestsAsync(string root, string? project, CancellationToken ct);

    /// <summary>
    /// Runs <c>scripts/stryker-sweep.sh</c> on <paramref name="arguments"/> under the heavy lock, with
    /// <paramref name="temporary"/> as its <c>TMPDIR</c>, on this process's output; its exit code.
    /// </summary>
    /// <param name="root">The checkout's top level.</param>
    /// <param name="arguments">The sweep's arguments.</param>
    /// <param name="temporary">Its temporary directory.</param>
    /// <param name="ct">A signal.</param>
    Task<int> SweepAsync(string root, IReadOnlyList<string> arguments, string temporary, CancellationToken ct);
}

/// <summary>Runs the scripts through <paramref name="runner"/>, each in the checkout's <c>src/</c>.</summary>
/// <param name="runner">Starts them.</param>
internal sealed class MutationScripts(IProcessRunner runner) : IMutationScripts
{
    public async Task<IReadOnlyList<string>> TargetsAsync(string root, CancellationToken ct)
    {
        var result = await runner.RunAsync(Script(root, "mutation-targets.sh"), [Src(root)], Src(root), ct);
        return result.ExitCode == 0
            ? result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            : throw new ToolStopException(result.StandardError.TrimEnd('\n'), 2);
    }

    public Task<int> UnitTestsAsync(string root, string? project, CancellationToken ct)
    {
        string[] scope = project is null ? ["--solution", "Anichron.slnx"] : ["--project", TestSubjects.TestsOf(project)];
        return HeavyAsync(root, ["dotnet", "test", .. scope], new Dictionary<string, string>(), ct);
    }

    public Task<int> SweepAsync(string root, IReadOnlyList<string> arguments, string temporary, CancellationToken ct)
        => HeavyAsync(root, [Script(root, "stryker-sweep.sh"), .. arguments], new Dictionary<string, string> { ["TMPDIR"] = temporary }, ct);

    private static string Src(string root) => Path.Combine(root, "src");

    private static string Script(string root, string name) => Path.Combine(root, "scripts", name);

    private Task<int> HeavyAsync(string root, IReadOnlyList<string> command, IReadOnlyDictionary<string, string> environment, CancellationToken ct)
    {
        var (script, arguments) = HeavyLock.Around(root, command);
        return runner.RunAttachedAsync(script, arguments, Src(root), environment, ct);
    }
}
