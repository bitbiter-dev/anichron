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
/// refuses a local run unless the source files it covers are passed. A changed test support file (a C# file in a unit
/// test project that is no <c>*Tests.cs</c>) selects, in a local run, the source files whose kills it can weaken
/// (<see cref="SupportNarrowing"/>), each narrowing printed. The paths in <c>stryker-config.json</c>'s
/// <c>since.ignore-changes-in</c> are left out of every list (<see cref="MutationSetup"/>).
/// </para>
/// <para>
/// A deleted source or test support file plans nothing by itself: what used it is changed too. A deleted
/// <c>*Tests.cs</c> selects its subject as a changed one does, and nothing when the file it is named after is deleted
/// with it. A rename is a deletion and a new file.
/// </para>
/// <para>
/// A weekly-only project (<see cref="TargetProjects.WeeklyOnly"/>) is no target here: a change to it or to what only
/// its tests read is named and plans nothing. It is mutated only when asked for: by a source file passed by hand, whole
/// by <c>--weekly</c>, and by <c>--all</c>.
/// </para>
/// <para>
/// <see cref="SweepRunner"/> runs the plan, after the unit tests of the projects it mutates. <c>--all</c> runs every
/// target project whole, after the whole unit suite.
/// </para>
/// <para>
/// CI's plan (<see cref="PlanEntry"/>) has one entry per run, or one per shard of a large run (<see cref="RunShards"/>).
/// A changed <c>*Tests.cs</c> that names no single source file adds a run <c>&lt;Project&gt; (changed tests)</c> with
/// <c>--since:&lt;merge-base&gt;</c>, minus that project's changed sources; that run is never split. A change a scoped
/// run cannot see runs whole, locally as in the plan (<see cref="UnseenAsync"/>, <see cref="NarrowAsync"/>):
/// </para>
/// <list type="bullet">
/// <item>
/// its own project: a non-C# file in a target project or its unit test project, a deleted <c>*Tests.cs</c> that names
/// no source file, or a test support file, locally only when it cannot be narrowed;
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
/// <param name="checkout">Where the earlier runs are recorded.</param>
/// <param name="scripts">Lists the target projects.</param>
/// <param name="runner">Runs the plan.</param>
/// <param name="output">Where the plan goes.</param>
/// <param name="error">Where the notes and refusals go.</param>
internal sealed class MutationChanged(
    IMutationGit git, IRunGit checkout, IMutationScripts scripts, SweepRunner runner, TextWriter output, TextWriter error)
{
    private const string src = MutationOptions.Src;
    private const string unseen = "changed beyond what a scoped run sees";
    private readonly Dictionary<string, List<string>> whole = [];
    private readonly Dictionary<string, string> cannotNarrow = [];
    private readonly List<Narrowed> narrowings = [];
    private MutationOptions options = null!;
    private string root = null!;
    private MutationSetup setup = null!;
    private TargetProjects? targets;
    private string? planned;
    private string mergeBase = null!;
    private readonly SortedSet<string> files = [with(StringComparer.Ordinal)];
    private readonly SortedSet<string> weekly = [with(StringComparer.Ordinal)];

    private string Src => Path.Combine(root, "src");

    private RunShards Shards => new(git, Src, setup);

    private TextWriter Notes => options.Mode == MutationMode.Matrix ? error : output;

    private static Task LineAsync(TextWriter writer, string line) => writer.WriteLineAsync(line);

    private static string Joined(IEnumerable<string> paths) => string.Join(' ', paths);

    private static bool In(string folder, string file) => file.StartsWith($"{folder}/", StringComparison.Ordinal);

    public async Task<int> RunAsync(MutationOptions asked, CancellationToken ct)
    {
        options = asked;
        root = await git.TopLevelAsync(ct);
        setup = MutationSetup.Read(Src);
        planned = await git.MergeBaseAsync(options.Base, ct);
        if (options.All)
        {
            return options.Mode == MutationMode.Print || (options.Mode == MutationMode.Run && options.Explicit.Count > 0)
                ? throw new ToolStopException("--all takes neither --print nor source files", 2)
                : await FullAsync("mutation target project", (await TargetsAsync(ct)).All(), MutationStep.AskedForAll, ct);
        }

        if (options.Weekly)
        {
            return (await TargetsAsync(ct)).WeeklyOnly is [_, ..] listed
                ? await FullAsync("weekly-only project", listed, MutationStep.AskedForWeekly, ct)
                : throw new ToolStopException("no project is mutated weekly only", 2);
        }

        mergeBase = planned ?? throw options.NoMergeBase;
        var sources = await git.ChangedAsync(mergeBase, [$"{src}*.cs", .. setup.Unread], deleted: false, ct);
        var reasons = await UnseenAsync(sources, ct);

        var unmapped = new List<string>();
        var outsideTests = new List<string>();
        var tests = new List<string>();
        foreach (var path in sources.Select(path => path[src.Length..]))
        {
            var project = TestSubjects.ProjectOf(path);
            if ((await TargetsAsync(ct)).IsWeeklyOnly(path))
                weekly.Add(path);
            else if (project is null)
                files.Add(path);
            else if (!await IsTargetAsync(project, ct))
                outsideTests.Add(path);
            else
                tests.Add(path);
        }

        foreach (var path in tests.Where(TestSubjects.IsTest))
        {
            var project = TestSubjects.ProjectOf(path)!;
            if (SubjectOf(project, path, []) is { } subject)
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

        await NarrowAsync(tests, ct);
        if (outsideTests.Count > 0)
            await LineAsync(Notes, $"not mutated (tests of no mutation target project): {Joined(outsideTests)}");

        weekly.ExceptWith(files);
        if (weekly.Count > 0)
            await LineAsync(Notes, TargetProjects.LeftOut(weekly));

        var narrowed = narrowings.SelectMany(narrowing => narrowing.Lines());
        if (files.Count == 0 && unmapped.Count == 0 && reasons.Count == 0 && whole.Count == 0)
            return await EmptyAsync([.. narrowed, $"nothing to mutate under src/ since {options.Base}"]);

        var (everyChange, weeklyOnly) = await TargetsAsync(ct);
        string[] projects = [.. everyChange, .. weeklyOnly.Where(project => FilesOf(project).Any())];
        var runs = projects
            .Where(project => whole.ContainsKey(MutationSetup.FolderOf(project))
                || files.Any(file => In(MutationSetup.FolderOf(project), file)))
            .ToList();
        var outside = files.Where(file => !runs.Exists(project => In(MutationSetup.FolderOf(project), file))).ToList();
        if (outside.Count > 0)
            reasons.Add($"changed outside every mutation target project: {Joined(outside)}");

        if (reasons.Count > 0)
        {
            var but = projects.Length < everyChange.Count + weeklyOnly.Count ? " but the weekly-only ones" : "";
            return await FullAsync($"mutation target project{but}", projects, string.Join("; ", reasons), ct);
        }

        var sinceRuns = projects
            .Where(project => unmapped.Exists(path => TestSubjects.ProjectOf(path) == MutationSetup.FolderOf(project)))
            .ToList();
        await Lines.WriteAsync(Notes, narrowed);
        foreach (var project in runs)
        {
            if (WholeReason(project) is { } reason)
                await LineAsync(Notes, $"running {MutationSetup.FolderOf(project)} whole: {reason}");
        }

        return options.Mode switch
        {
            MutationMode.Print => await PrintAsync(runs.Select(project => SweepOf(project).Args)),
            MutationMode.Matrix => await MatrixAsync(runs, sinceRuns, everyChange.Count, ct),
            _ => await RunProjectsAsync([.. runs.Select(SweepOf)], ct),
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
        if ((await TargetsAsync(ct)).IsWeeklyOnly(path))
        {
            weekly.Add(path);
            return;
        }

        var folder = MutationSetup.FolderOf(path);
        var project = TestSubjects.ProjectOf(path);
        var csharp = path.EndsWith(".cs", StringComparison.Ordinal);
        if (project is not null)
        {
            if (!await IsTargetAsync(project, ct))
                return;
            if (TestSubjects.IsTest(path))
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
    /// Runs whole each target project whose unit tests include a changed file, <c>since.ignore-changes-in</c> or not. One
    /// only a weekly-only project's tests include is left to the weekly run.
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
                    else if ((await TargetsAsync(ct)).IsWeeklyOnly(project))
                        weekly.Add(path[src.Length..]);
                }
            }
        }
    }

    /// <summary>
    /// Selects what the changed test support files among <paramref name="tests"/> can weaken, or runs their project whole
    /// when that cannot be told, when another change runs it whole, and in CI's plan.
    /// </summary>
    /// <param name="tests">The changed C# files in the unit tests of the target projects.</param>
    /// <param name="ct">A signal.</param>
    private async Task NarrowAsync(IReadOnlyList<string> tests, CancellationToken ct)
    {
        foreach (var changed in tests.GroupBy(path => TestSubjects.ProjectOf(path)!))
        {
            var support = changed.Where(path => !TestSubjects.IsTest(path)).ToList();
            if (support.Count == 0)
                continue;
            var narrowing = options.Mode == MutationMode.Matrix || whole.ContainsKey(changed.Key)
                ? null
                : (await SupportNarrowing.ReadAsync(root, checkout, ct)).Of(changed.Key, [.. changed], [.. changed]);
            if (narrowing is { Unknown: null })
            {
                narrowings.Add(narrowing);
                files.UnionWith(narrowing.Files);
                continue;
            }

            foreach (var path in support)
                RunWhole(changed.Key, path);
            if (narrowing is not null)
                cannotNarrow[changed.Key] = $" ({narrowing.Unknown})";
        }
    }

    private string? SubjectOf(string project, string test, IReadOnlyList<string> deleted)
        => TestSubjects.OfTest(Src, project, test, deleted);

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

    private async Task<TargetProjects> TargetsAsync(CancellationToken ct)
        => targets ??= await scripts.ListedAsync(root, ct);

    private async Task<bool> IsTargetAsync(string folder, CancellationToken ct)
        => (await TargetsAsync(ct)).EveryChange.Any(project => MutationSetup.FolderOf(project) == folder);

    private async Task<int> FullAsync(string every, IReadOnlyList<string> projects, string reason, CancellationToken ct)
    {
        await LineAsync(error, $"running every {every}: {reason}");
        return options.Mode switch
        {
            MutationMode.Print => await PrintAsync(projects.Select(project => Sweep.OfAll(project, setup, reason).Args)),
            MutationMode.Matrix => await LinesAsync(PlanEntry.Json("full", await EntriesAsync(projects, project => Shards.WholeAsync(project, reason, ct)))),
            _ => await RunProjectsAsync([.. projects.Select(project => Sweep.OfAll(project, setup, reason))], ct),
        };
    }

    private async Task<int> EmptyAsync(IEnumerable<string> notes)
    {
        await Lines.WriteAsync(Notes, notes);
        return options.Mode == MutationMode.Matrix ? await LinesAsync(PlanEntry.Json("changed", [])) : 0;
    }

    private Task<int> PrintAsync(IEnumerable<IReadOnlyList<string>> runs) => LinesAsync([.. runs.SelectMany(args => args)]);

    private Task<int> LinesAsync(params IEnumerable<string> lines) => Lines.WriteAsync(output, lines);

    private async Task<int> MatrixAsync(List<string> runs, List<string> sinceRuns, int targetCount, CancellationToken ct)
    {
        var entries = await EntriesAsync(runs, async project => WholeReason(project) is { } reason
            ? await Shards.WholeAsync(project, reason, ct)
            : await Shards.ScopedAsync(project, [.. FilesOf(project)], ct));
        entries.AddRange(sinceRuns
            .Where(project => !whole.ContainsKey(MutationSetup.FolderOf(project)))
            .Select(project => PlanEntry.Of(project, "changed tests", SinceArgs(project), null)));
        return await LinesAsync(PlanEntry.Json(whole.Count == targetCount ? "full" : "changed", entries));
    }

    private static async Task<List<PlanEntry>> EntriesAsync(IEnumerable<string> projects, Func<string, Task<IReadOnlyList<PlanEntry>>> run)
    {
        var entries = new List<PlanEntry>();
        foreach (var project in projects)
            entries.AddRange(await run(project));
        return entries;
    }

    private IEnumerable<string> FilesOf(string project) => files.Where(file => In(MutationSetup.FolderOf(project), file));

    private string? WholeReason(string project)
        => whole.TryGetValue(MutationSetup.FolderOf(project), out var paths)
            ? $"{unseen}: {Joined(paths)}{cannotNarrow.GetValueOrDefault(MutationSetup.FolderOf(project))}"
            : null;

    private List<string> SinceArgs(string project)
        => ["--project", Path.GetFileName(project), $"--since:{mergeBase}", .. setup.Without(FilesOf(project))];

    private Sweep SweepOf(string project)
        => WholeReason(project) is { } reason ? Sweep.OfAll(project, setup, reason) : Sweep.Of(project, setup, FilesOf(project));

    private async Task<int> RunProjectsAsync(IReadOnlyList<Sweep> sweeps, CancellationToken ct)
        => (await runner.RunAsync(
            new SweepPlan(root, setup, [.. (await TargetsAsync(ct)).EveryChange.Select(MutationSetup.FolderOf)], sweeps, options.All ? null : [.. sweeps.Select(sweep => sweep.Folder)], planned), ct)).ExitCode;
}
