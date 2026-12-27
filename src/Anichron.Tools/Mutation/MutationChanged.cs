using Anichron.Tools.Stryker.Runs;

namespace Anichron.Tools.Mutation;

/// <summary>
/// <c>scripts/mutation-changed.sh</c>: plans the Stryker runs for what changed, then prints them, prints CI's plan or
/// runs them (<see cref="MutationMode"/>).
/// </summary>
/// <remarks>
/// <para>
/// What changed is every C# file since the merge-base, committed, staged, unstaged or untracked. A changed test file
/// selects its subject in the project it tests (<see cref="TestSubjects"/>); the tests of a project that is no mutation
/// target (<c>scripts/mutation-targets.sh</c>) are not mutated. A changed <c>*Tests.cs</c> that names no source file
/// refuses a local run unless the source files it covers are passed. The paths in <c>stryker-config.json</c>'s
/// <c>since.ignore-changes-in</c> are left out of every list (<see cref="MutationSetup"/>).
/// </para>
/// <para>
/// A deleted source or test support file plans nothing by itself: what used it is changed too. A deleted
/// <c>*Tests.cs</c> selects its subject as a changed one does, and nothing when the file it is named after is deleted
/// with it. A rename is a deletion and a new file.
/// </para>
/// <para>
/// A run goes through <c>scripts/stryker-sweep.sh</c> against the project's own unit test project, one after another
/// under the heavy lock, each with its own <c>TMPDIR</c>; the unit tests of the projects it mutates run first, and
/// a failing one runs no Stryker. <c>--all</c> runs every target project whole, after the whole unit suite.
/// <see cref="RunRecorder"/> records each run.
/// </para>
/// <para>
/// CI's plan (<see cref="PlanEntry"/>) has one entry per run. A changed <c>*Tests.cs</c> that names no single source
/// file adds a run <c>&lt;Project&gt; (changed tests)</c> with <c>--since:&lt;merge-base&gt;</c>, minus that project's
/// changed sources. A change a scoped run cannot see runs whole, locally as in the plan (<see cref="UnseenAsync"/>):
/// </para>
/// <list type="bullet">
/// <item>
/// its own project: a non-C# file in a target project or its unit test project, a test support file (a C# file there
/// that is no <c>*Tests.cs</c>), or a deleted <c>*Tests.cs</c> that names no source file;
/// </item>
/// <item>
/// every target project: a root build input (<c>Directory.*</c>, <c>.editorconfig</c>, <c>stryker-config.json</c>, the
/// solution), a central package change beyond its versions, a file in a project that is no mutation target, or a
/// changed dotnet-stryker version;
/// </item>
/// <item>
/// nothing: a version-only central package change, the lock file of a project that is no target, a file in no .NET
/// project, or in the tests of a project that is no target.
/// </item>
/// </list>
/// <para>The plan's scope is <c>full</c> when every target project runs whole, else <c>changed</c>.</para>
/// </remarks>
/// <param name="git">The repository.</param>
/// <param name="scripts">The scripts it runs.</param>
/// <param name="output">Where the plan and the runs' progress go.</param>
/// <param name="error">Where the notes and refusals go.</param>
/// <param name="temporaryRoot">Where the runs' temporary directories go: the <c>TMPDIR</c>.</param>
/// <param name="recorder">Records the run.</param>
internal sealed class MutationChanged(
    IMutationGit git, IMutationScripts scripts, TextWriter output, TextWriter error, string temporaryRoot, RunRecorder recorder)
{
    private const string src = MutationOptions.Src;
    private const string testSuffix = "Tests.cs";
    private const string unseen = "changed beyond what a scoped run sees";
    private readonly Dictionary<string, List<string>> whole = [];
    private MutationOptions options = null!;
    private string root = null!;
    private MutationSetup setup = null!;
    private IReadOnlyList<string>? targets;
    private string mergeBase = null!;
    private readonly SortedSet<string> files = [with(StringComparer.Ordinal)];

    private string Src => Path.Combine(root, "src");

    private TextWriter Notes => options.Mode == MutationMode.Matrix ? error : output;

    private static Task LineAsync(TextWriter writer, string line) => writer.WriteLineAsync(line);

    private static string Joined(IEnumerable<string> paths) => string.Join(' ', paths);

    private static bool In(string folder, string file) => file.StartsWith($"{folder}/", StringComparison.Ordinal);

    public async Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        options = MutationOptions.Parse(arguments);
        root = await git.TopLevelAsync(ct);
        setup = MutationSetup.Read(Src);
        if (options.All)
        {
            return options.Mode == MutationMode.Print || (options.Mode == MutationMode.Run && options.Explicit.Count > 0)
                ? throw new ToolStopException("--all takes neither --print nor source files", 2)
                : await FullAsync(MutationStep.AskedForAll, ct);
        }

        mergeBase = await git.MergeBaseAsync(options.Base, ct)
            ?? throw new ToolStopException(
                $"cannot find a merge-base with '{options.Base}'; fetch it or pass --base <ref>", 2);
        var sources = await git.ChangedAsync(mergeBase, [$"{src}*.cs", .. setup.Unread], deleted: false, ct);
        var reasons = await UnseenAsync(sources, ct);

        var unmapped = new List<string>();
        var outsideTests = new List<string>();
        foreach (var path in sources.Select(path => path[src.Length..]))
        {
            var project = TestSubjects.ProjectOf(path);
            if (project is null)
                files.Add(path);
            else if (!await IsTargetAsync(project, ct))
                outsideTests.Add(path);
            else if (!path.EndsWith(testSuffix, StringComparison.Ordinal))
                RunWhole(project, path);
            else if (SubjectOf(project, path, []) is { } subject)
                files.Add(subject);
            else
                unmapped.Add(path);
        }

        foreach (var file in options.Explicit)
        {
            if (!File.Exists(Path.Combine(Src, file)))
                throw new ToolStopException($"explicit source file not found under src/: {file}", 2);
            files.Add(file);
        }

        if (unmapped.Count > 0 && options.Mode != MutationMode.Matrix)
        {
            await LineAsync(error, "changed test files that name no single source file:");
            foreach (var path in unmapped)
                await LineAsync(error, $"  {path}");
            if (options.Explicit.Count == 0)
            {
                await LineAsync(error, "pass the source files they cover, relative to src/, e.g.");
                await LineAsync(error, "  scripts/mutation-changed.sh Anichron.API/Endpoints/AdminUserEndpoints.cs");
                return 1;
            }
        }

        if (outsideTests.Count > 0)
            await LineAsync(Notes, $"not mutated (tests of no mutation target project): {Joined(outsideTests)}");

        if (files.Count == 0 && unmapped.Count == 0 && reasons.Count == 0 && whole.Count == 0)
            return await EmptyAsync($"nothing to mutate under src/ since {options.Base}");

        var projects = await TargetsAsync(ct);
        var runs = projects
            .Where(project => whole.ContainsKey(MutationSetup.FolderOf(project))
                || files.Any(file => In(MutationSetup.FolderOf(project), file)))
            .ToList();
        var outside = files.Where(file => !runs.Exists(project => In(MutationSetup.FolderOf(project), file))).ToList();
        if (outside.Count > 0)
            reasons.Add($"changed outside every mutation target project: {Joined(outside)}");

        if (reasons.Count > 0)
            return await FullAsync(string.Join("; ", reasons), ct);

        var sinceRuns = projects
            .Where(project => unmapped.Exists(path => TestSubjects.ProjectOf(path) == MutationSetup.FolderOf(project)))
            .ToList();
        foreach (var project in runs)
        {
            if (WholeReason(project) is { } reason)
                await LineAsync(Notes, $"running {MutationSetup.FolderOf(project)} whole: {reason}");
        }

        return options.Mode switch
        {
            MutationMode.Print => await PrintAsync(runs.Select(LocalArgs)),
            MutationMode.Matrix => await MatrixAsync(runs, sinceRuns, projects.Count),
            _ => await RunProjectsAsync([.. runs.Select(project => new Sweep(project, LocalArgs(project), WholeReason(project)))], ct),
        };
    }

    /// <summary>
    /// The reasons to run every target project whole, from the changed paths beyond <paramref name="sources"/>; the
    /// projects to run whole go in <see cref="whole"/>, the subjects of deleted tests in <see cref="files"/>.
    /// </summary>
    /// <param name="sources">The changed C# files that still exist.</param>
    /// <param name="ct">A signal.</param>
    private async Task<List<string>> UnseenAsync(IReadOnlyList<string> sources, CancellationToken ct)
    {
        var reasons = new List<string>();
        var roots = new List<string>();
        var beyond = new List<string>();
        var changed = await git.ChangedAsync(mergeBase, ["src", .. setup.Unread], deleted: true, ct);
        var paths = changed.Except(sources).Select(path => path[src.Length..]).ToList();
        foreach (var path in paths)
        {
            if (path == "Directory.Packages.props")
            {
                if (!await VersionsOnlyAsync(ct))
                    reasons.Add($"a central package change beyond versions: {path}");
            }
            else if (path.StartsWith("Directory.", StringComparison.Ordinal) || path is ".editorconfig" or "stryker-config.json"
                || path.EndsWith(".slnx", StringComparison.Ordinal))
            {
                roots.Add(path);
            }
            else if (path.Contains('/', StringComparison.Ordinal))
            {
                await ClassifyAsync(path, paths, beyond, ct);
            }
        }

        await RunReadersAsync(ct);
        if (roots.Count > 0)
            reasons.Add($"a shared build input changed: {Joined(roots)}");
        if (beyond.Count > 0)
            reasons.Add($"changed outside every mutation target project: {Joined(beyond)}");
        var was = MutationSetup.StrykerVersion(await git.ShowAsync(mergeBase, ".config/dotnet-tools.json", ct));
        var tools = Path.Combine(root, ".config", "dotnet-tools.json");
        var now = MutationSetup.StrykerVersion(File.Exists(tools) ? await File.ReadAllTextAsync(tools, ct) : null);
        if (was != now)
            reasons.Add($"the Stryker version changed: {was ?? "none"} -> {now ?? "none"}");
        return reasons;
    }

    /// <summary>
    /// Runs the target project a changed path in a project folder reaches whole, or adds the path to
    /// <paramref name="beyond"/> when it reaches every target project. A C# file here is a deleted one.
    /// </summary>
    /// <param name="path">Relative to <c>src/</c>.</param>
    /// <param name="paths">Every such path.</param>
    /// <param name="beyond">The paths changed outside every target project.</param>
    /// <param name="ct">A signal.</param>
    private async Task ClassifyAsync(string path, List<string> paths, List<string> beyond, CancellationToken ct)
    {
        var folder = MutationSetup.FolderOf(path);
        var project = TestSubjects.ProjectOf(path);
        var csharp = path.EndsWith(".cs", StringComparison.Ordinal);
        if (project is not null)
        {
            if (!await IsTargetAsync(project, ct))
                return;
            if (path.EndsWith(testSuffix, StringComparison.Ordinal))
                SelectDeletedTest(project, path, paths);
            else if (!csharp)
                RunWhole(project, path);
        }
        else if (await IsTargetAsync(folder, ct))
        {
            if (!csharp)
                RunWhole(folder, path);
        }
        else if (path != $"{folder}/packages.lock.json" && setup.SolutionFolders.Contains(folder))
        {
            beyond.Add(path);
        }
    }

    /// <summary>
    /// Selects a deleted test's subject, or runs its project whole when it names none; a subject deleted with it has no
    /// mutants left.
    /// </summary>
    /// <param name="project">The project it tested.</param>
    /// <param name="test">The deleted test file.</param>
    /// <param name="paths">The changed paths, every deleted C# file among them.</param>
    private void SelectDeletedTest(string project, string test, List<string> paths)
    {
        var deleted = paths.FindAll(path => In(project, path));
        var subject = SubjectOf(project, test, deleted);
        if (subject is null)
            RunWhole(project, test);
        else if (!deleted.Contains(subject))
            files.Add(subject);
    }

    /// <summary>
    /// Runs whole each target project whose unit tests include a changed file, <c>since.ignore-changes-in</c> or not.
    /// </summary>
    /// <param name="ct">A signal.</param>
    private async Task RunReadersAsync(CancellationToken ct)
    {
        foreach (var (include, projects) in setup.TestInputs)
        {
            foreach (var path in await git.ChangedAsync(mergeBase, [MutationSetup.Pathspec(include)], deleted: true, ct))
            {
                foreach (var project in projects)
                {
                    if (await IsTargetAsync(project, ct))
                        RunWhole(project, path[src.Length..]);
                }
            }
        }
    }

    private string? SubjectOf(string project, string test, IReadOnlyList<string> deleted)
        => TestSubjects.SubjectOf(Src, project, Path.GetFileName(test)[..^testSuffix.Length], deleted);

    private void RunWhole(string folder, string path)
    {
        if (!whole.TryGetValue(folder, out var paths))
            whole[folder] = paths = [];
        if (!paths.Contains(path))
            paths.Add(path);
    }

    private async Task<bool> VersionsOnlyAsync(CancellationToken ct)
    {
        var was = await git.ShowAsync(mergeBase, $"{src}Directory.Packages.props", ct);
        var now = Path.Combine(Src, "Directory.Packages.props");
        return was is not null && File.Exists(now) && MutationSetup.VersionsOnly(was, await File.ReadAllTextAsync(now, ct));
    }

    private async Task<IReadOnlyList<string>> TargetsAsync(CancellationToken ct)
        => targets ??= await scripts.TargetsAsync(root, ct) is [_, ..] listed
            ? listed
            : throw new ToolStopException("scripts/mutation-targets.sh listed no projects", 2);

    private async Task<bool> IsTargetAsync(string folder, CancellationToken ct)
        => (await TargetsAsync(ct)).Any(project => MutationSetup.FolderOf(project) == folder);

    private async Task<int> FullAsync(string reason, CancellationToken ct)
    {
        await LineAsync(error, $"running every mutation target project: {reason}");
        var projects = await TargetsAsync(ct);
        return options.Mode switch
        {
            MutationMode.Print => await PrintAsync(projects.Select(WholeArgs)),
            MutationMode.Matrix => await LinesAsync(PlanEntry.Json("full", projects.Select(project => WholeEntry(project, reason)))),
            _ => await RunProjectsAsync([.. projects.Select(project => new Sweep(project, WholeArgs(project), reason))], ct),
        };
    }

    private async Task<int> EmptyAsync(string message)
    {
        await LineAsync(Notes, message);
        return options.Mode == MutationMode.Matrix ? await LinesAsync(PlanEntry.Json("changed", [])) : 0;
    }

    private Task<int> PrintAsync(IEnumerable<IReadOnlyList<string>> runs) => LinesAsync([.. runs.SelectMany(args => args)]);

    private Task<int> LinesAsync(params IEnumerable<string> lines) => Lines.WriteAsync(output, lines);

    private Task<int> MatrixAsync(List<string> runs, List<string> sinceRuns, int targetCount)
    {
        var entries = runs
            .Select(project => WholeReason(project) is { } reason
                ? WholeEntry(project, reason)
                : Entry(project, "", ScopedArgs(project)))
            .Concat(sinceRuns
                .Where(project => !whole.ContainsKey(MutationSetup.FolderOf(project)))
                .Select(project => Entry(project, " (changed tests)", SinceArgs(project))))
            .ToList();
        var scope = entries.Count == targetCount && entries.TrueForAll(entry => entry.Reason is not null) ? "full" : "changed";
        return LinesAsync(PlanEntry.Json(scope, entries));
    }

    private static PlanEntry WholeEntry(string project, string reason)
        => new(Path.GetFileNameWithoutExtension(project), Path.GetFileName(project), ["--project", Path.GetFileName(project)], reason);

    private static PlanEntry Entry(string project, string suffix, IReadOnlyList<string> args)
        => new(Path.GetFileNameWithoutExtension(project) + suffix, Path.GetFileName(project), args, null);

    private IEnumerable<string> FilesOf(string project) => files.Where(file => In(MutationSetup.FolderOf(project), file));

    private string? WholeReason(string project)
        => whole.TryGetValue(MutationSetup.FolderOf(project), out var paths) ? $"{unseen}: {Joined(paths)}" : null;

    private IReadOnlyList<string> LocalArgs(string project) => WholeReason(project) is null ? ScopedArgs(project) : WholeArgs(project);

    private List<string> WholeArgs(string project) => ["--project", Path.GetFileName(project), .. setup.Exclusions];

    private List<string> ScopedArgs(string project)
        => ["--project", Path.GetFileName(project), .. FilesOf(project).SelectMany(file => new[] { "-m", $"**/{file}" }), .. setup.Exclusions];

    private List<string> SinceArgs(string project)
        => ["--project", Path.GetFileName(project), $"--since:{mergeBase}", .. setup.Exclusions,
            .. FilesOf(project).SelectMany(file => new[] { "-m", $"!**/{file}" })];

    /// <summary>
    /// Runs the unit tests first, then <c>scripts/stryker-sweep.sh</c> over each project, one after another under the
    /// heavy lock, each with a <c>TMPDIR</c> of its own; the worst exit status wins.
    /// </summary>
    /// <param name="sweeps">The Stryker runs.</param>
    /// <param name="ct">A signal.</param>
    private Task<int> RunProjectsAsync(IReadOnlyList<Sweep> sweeps, CancellationToken ct)
        => recorder.RunAsync(
            async () =>
            {
                if (!await UnitTestsPassAsync(sweeps.Select(sweep => sweep.Folder), ct))
                {
                    await LineAsync(error, "== unit tests failed: fix them before mutating; a failing test fails its project's Stryker run");
                    return 1;
                }

                using var temporary = new ScratchDirectory(temporaryRoot, "mutation-changed.");
                var worst = 0;
                foreach (var sweep in sweeps)
                    worst = Math.Max(worst, await SweepAsync(sweep, temporary, ct));
                return worst;
            },
            ct);

    private async Task<int> SweepAsync(Sweep sweep, ScratchDirectory temporary, CancellationToken ct)
    {
        var name = Path.GetFileNameWithoutExtension(sweep.Project);
        var own = Directory.CreateDirectory(Path.Combine(temporary.Path, name));
        var step = new RecordedStep(sweep.Folder, MutationStep.Mutation, SweepPhases.Stryker)
        {
            Whole = sweep.Whole,
            Files = sweep.Whole is null ? [.. FilesOf(sweep.Project).Select(file => src + file)] : [],
            Inputs = () => InputsOf(sweep.Folder),
            Results = () => new SweepReport(root, sweep.Folder).Results,
        };
        await LineAsync(output, $"== {name}");
        var status = await recorder.StepAsync(step, shown => scripts.SweepAsync(root, step.Turn, sweep.Args, own.FullName, shown, ct), ct);
        await LineAsync(output, $"== {name}: exit {status}");
        return status;
    }

    /// <summary>Whether every unit test passes: those of <paramref name="projects"/>, or the whole suite for <c>--all</c>.</summary>
    /// <param name="projects">The folders of the projects to mutate.</param>
    /// <param name="ct">A signal.</param>
    private async Task<bool> UnitTestsPassAsync(IEnumerable<string> projects, CancellationToken ct)
    {
        if (options.All)
        {
            await LineAsync(output, "== unit tests");
            return await TestsPassAsync(null, ct);
        }

        var passed = true;
        foreach (var project in projects)
        {
            await LineAsync(output, $"== {project}: unit tests");
            passed &= await TestsPassAsync(project, ct);
        }

        return passed;
    }

    private async Task<bool> TestsPassAsync(string? project, CancellationToken ct)
    {
        var step = new RecordedStep(project ?? "every project", MutationStep.UnitTests, SweepPhases.UnitTests)
        {
            Inputs = () => project is null ? ["src"] : InputsOf(project),
        };
        return await recorder.StepAsync(step, shown => scripts.UnitTestsAsync(root, project, shown, ct), ct) == 0;
    }

    /// <summary>What a run of <paramref name="folder"/>'s project and its unit tests is built from: the pinned tools and the sweep's script, the files directly in <c>src/</c>, the projects they are built from, and the files the tests include. A file a test opens by its path is not among them.</summary>
    /// <param name="folder">The project's folder.</param>
    private IReadOnlyList<string> InputsOf(string folder)
        => [".config/dotnet-tools.json", "global.json", "scripts/stryker-sweep.sh", $":(glob){src}*", .. MutationSetup.BuiltFrom(Src, folder).Select(built => src + built),
            .. setup.TestInputs.Where(input => input.Value.Contains(folder)).Select(input => MutationSetup.Pathspec(input.Key))];

    /// <summary>One Stryker run.</summary>
    /// <param name="Project">The csproj path.</param>
    /// <param name="Args">Its arguments.</param>
    /// <param name="Whole">Why it mutates the whole project, or <c>null</c> when it does not.</param>
    private sealed record Sweep(string Project, IReadOnlyList<string> Args, string? Whole)
    {
        public string Folder => MutationSetup.FolderOf(Project);
    }
}
