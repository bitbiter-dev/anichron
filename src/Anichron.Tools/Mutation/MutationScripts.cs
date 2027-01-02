using Anichron.Tools.Processes;

namespace Anichron.Tools.Mutation;

/// <summary>The repository's own scripts behind a local mutation run, from the checkout at a top level it names.</summary>
internal interface IMutationScripts
{
    /// <summary>The mutation targets <c>scripts/mutation-targets.sh</c> lists.</summary>
    /// <param name="root">The checkout's top level.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">The script failed, exit code 2.</exception>
    Task<TargetProjects> TargetsAsync(string root, CancellationToken ct);

    /// <summary>Runs unit tests under the heavy lock (<see cref="HeavyLock"/>), as a short turn, built into the mutation runs' own output; their exit code.</summary>
    /// <param name="root">The checkout's top level.</param>
    /// <param name="project">The folder of the project whose own tests run; <c>null</c> for the whole suite.</param>
    /// <param name="output">Where their output and error go as they come, or <c>null</c> for this process's own.</param>
    /// <param name="ct">A signal.</param>
    Task<int> UnitTestsAsync(string root, string? project, TextWriter? output, CancellationToken ct);

    /// <summary>
    /// Runs <c>scripts/stryker-sweep.sh</c> on <paramref name="arguments"/> under the heavy lock, with
    /// <paramref name="temporary"/> as its <c>TMPDIR</c> and its reports in <paramref name="reports"/>, built into the
    /// mutation runs' own output; its exit code.
    /// </summary>
    /// <param name="root">The checkout's top level.</param>
    /// <param name="turn">How long it takes.</param>
    /// <param name="arguments">The sweep's arguments.</param>
    /// <param name="temporary">Its temporary directory.</param>
    /// <param name="reports">The folder of its reports, an absolute path.</param>
    /// <param name="output">Where its output and error go as they come, or <c>null</c> for this process's own.</param>
    /// <param name="ct">A signal.</param>
    Task<int> SweepAsync(string root, TurnKind turn, IReadOnlyList<string> arguments, string temporary, string reports, TextWriter? output, CancellationToken ct);
}

/// <summary>The mutation target projects, each a csproj path relative to <c>src/</c>.</summary>
/// <param name="EveryChange">Those a change to them is mutated in.</param>
/// <param name="WeeklyOnly">Those only the weekly full run and a sweep someone asks for mutate (ADR 0028).</param>
internal sealed record TargetProjects(IReadOnlyList<string> EveryChange, IReadOnlyList<string> WeeklyOnly)
{
    public IReadOnlyList<string> All() => [.. EveryChange, .. WeeklyOnly];

    /// <summary>Whether <paramref name="path"/> is in a weekly-only project or its unit tests.</summary>
    /// <param name="path">Relative to <c>src/</c>.</param>
    public bool IsWeeklyOnly(string path)
        => WeeklyOnly.Select(MutationSetup.FolderOf).Contains(TestSubjects.ProjectOf(path) ?? MutationSetup.FolderOf(path));

    /// <summary>Says that <paramref name="paths"/> are changed or hold survivors and yet are not mutated.</summary>
    /// <param name="paths">Paths of weekly-only projects or their unit tests.</param>
    public static string LeftOut(IEnumerable<string> paths)
        => $"not mutated (only the weekly full run does, or a run asked for with --weekly or by source file): {string.Join(' ', paths)}";
}

/// <summary>The mutation target projects, which no run does without.</summary>
internal static class MutationTargets
{
    /// <summary>What <see cref="IMutationScripts.TargetsAsync"/> lists.</summary>
    /// <param name="scripts">The scripts.</param>
    /// <param name="root">The checkout's top level.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">It failed or listed none, exit code 2.</exception>
    public static async Task<TargetProjects> ListedAsync(this IMutationScripts scripts, string root, CancellationToken ct)
        => await scripts.TargetsAsync(root, ct) is { EveryChange: [_, ..] } listed
            ? listed
            : throw new ToolStopException("scripts/mutation-targets.sh listed no projects", 2);
}

/// <summary>Runs the scripts through <paramref name="runner"/>, each in the checkout's <c>src/</c>.</summary>
/// <param name="runner">Starts them.</param>
internal sealed class MutationScripts(IProcessRunner runner) : IMutationScripts
{
    public async Task<TargetProjects> TargetsAsync(string root, CancellationToken ct)
    {
        var result = await runner.RunAsync(Script(root, "mutation-targets.sh"), [Src(root)], Src(root), ct);
        if (result.ExitCode != 0)
            throw new ToolStopException(result.StandardError.TrimEnd('\n'), 2);
        var lines = result.StandardOutput.Split('\n');
        return new TargetProjects(OfKind("target "), OfKind("weekly "));

        string[] OfKind(string kind) => [.. lines.Where(line => line.StartsWith(kind, StringComparison.Ordinal)).Select(line => line[kind.Length..])];
    }

    public Task<int> UnitTestsAsync(string root, string? project, TextWriter? output, CancellationToken ct)
    {
        string[] scope = project is null ? ["--solution", "Anichron.slnx"] : ["--project", TestSubjects.TestsOf(project)];
        return HeavyLock.RunAsync(runner, TurnKind.Short, $"mutation: dotnet test {string.Join(' ', scope)}", ["dotnet", "test", .. scope], Src(root), BuildEnvironment(root), output, ct);
    }

    public Task<int> SweepAsync(string root, TurnKind turn, IReadOnlyList<string> arguments, string temporary, string reports, TextWriter? output, CancellationToken ct)
        => HeavyLock.RunAsync(
            runner,
            turn,
            $"mutation: {string.Join(' ', ["stryker-sweep.sh", .. arguments])}",
            [Script(root, "stryker-sweep.sh"), .. arguments, "--output", reports],
            Src(root),
            new Dictionary<string, string>(BuildEnvironment(root)) { ["TMPDIR"] = temporary },
            output,
            ct);

    /// <summary>The variable that has MSBuild build outside the output every other build of the checkout writes to.</summary>
    /// <param name="root">The checkout's top level.</param>
    private static Dictionary<string, string> BuildEnvironment(string root) => new() { ["ArtifactsPath"] = Path.Combine(Src(root), ".artifacts", "mutation") };

    private static string Src(string root) => Path.Combine(root, "src");

    private static string Script(string root, string name) => Path.Combine(root, "scripts", name);
}
