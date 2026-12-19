using Anichron.Tools.Processes;

namespace Anichron.Tools.Mutation;

/// <summary>
/// <c>scripts/mutation-changed.sh</c>: plans the Stryker runs for what changed, then prints them, prints CI's plan or
/// runs them (<see cref="MutationMode"/>).
/// </summary>
/// <remarks>
/// <para>
/// What changed is every C# file since the merge-base, committed, staged, unstaged or untracked. A changed test file
/// selects its subject in the project it tests (<see cref="TestSubjects"/>); the tests of a project that is no mutation
/// target (<c>scripts/mutation-targets.sh</c>) are not mutated. Test changes that map to no source file refuse a local
/// run unless the source files they cover are passed. The paths in <c>stryker-config.json</c>'s
/// <c>since.ignore-changes-in</c> are left out of every list (<see cref="MutationSetup"/>).
/// </para>
/// <para>
/// A run goes through <c>scripts/stryker-sweep.sh</c> against the project's own unit test project, one after another
/// under the heavy lock, each with its own <c>TMPDIR</c>; the unit suite runs once first, and a failing suite runs no
/// Stryker. <c>--all</c> runs every target project whole.
/// </para>
/// <para>
/// CI's plan (<see cref="PlanEntry"/>) has one entry per run. A changed <c>*Tests.cs</c> that names no single source
/// file adds a run <c>&lt;Project&gt; (changed tests)</c> with <c>--since:&lt;merge-base&gt;</c>, minus that project's
/// changed sources. A change a scoped run cannot see runs whole, locally as in the plan (<see cref="UnseenAsync"/>):
/// </para>
/// <list type="bullet">
/// <item>its own project: a non-C# or deleted C# file in a target project or its unit test project;</item>
/// <item>
/// every target project: a root build input (<c>Directory.*</c>, <c>.editorconfig</c>, <c>stryker-config.json</c>, the
/// solution), a central package change beyond its versions, a file in a project that is no mutation target, or a
/// changed dotnet-stryker version; in the plan also a changed test file that names no source file;
/// </item>
/// <item>
/// nothing: a version-only central package change, the lock file of a project that is no target, a file in no .NET
/// project, or in the tests of a project that is no target.
/// </item>
/// </list>
/// <para>The plan's scope is <c>full</c> when every target project runs whole, else <c>changed</c>.</para>
/// </remarks>
/// <param name="git">The repository.</param>
/// <param name="runner">Starts the scripts.</param>
/// <param name="output">Where the plan and the runs' progress go.</param>
/// <param name="error">Where the notes and refusals go.</param>
/// <param name="temporaryRoot">Where the runs' temporary directories go: the <c>TMPDIR</c>.</param>
internal sealed class MutationChanged(IMutationGit git, IProcessRunner runner, TextWriter output, TextWriter error, string temporaryRoot)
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
    private List<string> files = [];

    private string Src => Path.Combine(root, "src");

    private string Scripts => Path.Combine(root, "scripts");

    private TextWriter Notes => options.Mode == MutationMode.Matrix ? error : output;

    public async Task<int> RunAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        try
        {
            return await PlanAsync(arguments, ct);
        }
        catch (MutationStopException stop)
        {
            await LineAsync(error, stop.Message);
            return stop.ExitCode;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await LineAsync(error, "stopped by a signal");
            return 1;
        }
    }

    private static Task LineAsync(TextWriter writer, string line) => writer.WriteLineAsync(line);

    private static string Joined(IEnumerable<string> paths) => string.Join(' ', paths);

    private static bool In(string folder, string file) => file.StartsWith($"{folder}/", StringComparison.Ordinal);

    private async Task<int> PlanAsync(IReadOnlyList<string> arguments, CancellationToken ct)
    {
        options = MutationOptions.Parse(arguments);
        root = await git.TopLevelAsync(ct);
        setup = MutationSetup.Read(Src);
        if (options.All)
        {
            return options.Mode == MutationMode.Print || (options.Mode == MutationMode.Run && options.Explicit.Count > 0)
                ? throw new MutationStopException("--all takes neither --print nor source files", 2)
                : await FullAsync("asked for with --all", ct);
        }

        mergeBase = await git.MergeBaseAsync(options.Base, ct)
            ?? throw new MutationStopException(
                $"cannot find a merge-base with '{options.Base}'; fetch it or pass --base <ref>", 2);
        var sources = await git.ChangedAsync(mergeBase, [$"{src}*.cs", .. setup.Unread], deleted: false, ct);
        var reasons = await UnseenAsync(sources, ct);

        var mapped = new List<string>();
        var unmapped = new List<string>();
        var sinceFolders = new HashSet<string>(StringComparer.Ordinal);
        var support = new List<string>();
        var outsideTests = new List<string>();
        foreach (var path in sources.Select(path => path[src.Length..]))
        {
            var project = TestSubjects.ProjectOf(path);
            if (project is null)
            {
                mapped.Add(path);
                continue;
            }

            if (!await IsTargetAsync(project, ct))
            {
                outsideTests.Add(path);
                continue;
            }

            var file = Path.GetFileName(path);
            var test = file.EndsWith(testSuffix, StringComparison.Ordinal);
            var match = test ? TestSubjects.SubjectOf(Src, project, file[..^testSuffix.Length]) : null;
            if (match is not null)
            {
                mapped.Add(match);
                continue;
            }

            unmapped.Add(path);
            if (test)
                sinceFolders.Add(project);
            else
                support.Add(path);
        }

        foreach (var file in options.Explicit)
        {
            if (!File.Exists(Path.Combine(Src, file)))
                throw new MutationStopException($"explicit source file not found under src/: {file}", 2);
            mapped.Add(file);
        }

        if (support.Count > 0 && options.Mode == MutationMode.Matrix)
            reasons.Add($"changed test files that name no single source file: {Joined(support)}");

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

        if (mapped.Count == 0 && sinceFolders.Count == 0 && reasons.Count == 0 && whole.Count == 0)
            return await EmptyAsync($"nothing changed under src/ since {options.Base}; nothing to mutate");

        var projects = await TargetsAsync(ct);
        files = [.. mapped.Distinct().Order(StringComparer.Ordinal)];
        var runs = projects
            .Where(project => whole.ContainsKey(MutationSetup.FolderOf(project))
                || files.Exists(file => In(MutationSetup.FolderOf(project), file)))
            .ToList();
        var outside = files.Where(file => !runs.Exists(project => In(MutationSetup.FolderOf(project), file))).ToList();
        if (outside.Count > 0)
            reasons.Add($"changed outside every mutation target project: {Joined(outside)}");

        if (reasons.Count > 0)
            return await FullAsync(string.Join("; ", reasons), ct);

        var sinceRuns = projects.Where(project => options.Mode == MutationMode.Matrix && sinceFolders.Contains(MutationSetup.FolderOf(project))).ToList();
        foreach (var project in runs)
        {
            var folder = MutationSetup.FolderOf(project);
            if (whole.TryGetValue(folder, out var paths))
                await LineAsync(Notes, $"running {folder} whole: {unseen}: {Joined(paths)}");
        }

        return options.Mode switch
        {
            MutationMode.Print => await PrintAsync(runs.Select(LocalArgs)),
            MutationMode.Matrix => await MatrixAsync(runs, sinceRuns, projects.Count),
            _ => await RunProjectsAsync([.. runs.Select(project => (project, LocalArgs(project)))], ct),
        };
    }

    /// <summary>
    /// The reasons to run every target project whole, from the changed paths beyond <paramref name="sources"/>; the
    /// projects to run whole go in <see cref="whole"/>.
    /// </summary>
    /// <param name="sources">The changed C# files.</param>
    /// <param name="ct">A signal.</param>
    private async Task<List<string>> UnseenAsync(IReadOnlyList<string> sources, CancellationToken ct)
    {
        var reasons = new List<string>();
        var roots = new List<string>();
        var beyond = new List<string>();
        var changed = await git.ChangedAsync(mergeBase, ["src", .. setup.Unread], deleted: true, ct);
        foreach (var path in changed.Except(sources).Select(path => path[src.Length..]))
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
                await ClassifyAsync(path, beyond, ct);
            }
        }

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
    /// <paramref name="beyond"/> when it reaches every target project.
    /// </summary>
    /// <param name="path">Relative to <c>src/</c>.</param>
    /// <param name="beyond">The paths changed outside every target project.</param>
    /// <param name="ct">A signal.</param>
    private async Task ClassifyAsync(string path, List<string> beyond, CancellationToken ct)
    {
        var folder = MutationSetup.FolderOf(path);
        var project = TestSubjects.ProjectOf(path);
        if (project is not null)
        {
            if (await IsTargetAsync(project, ct))
                RunWhole(project, path);
        }
        else if (await IsTargetAsync(folder, ct))
        {
            RunWhole(folder, path);
        }
        else if (path != $"{folder}/packages.lock.json" && setup.SolutionFolders.Contains(folder))
        {
            beyond.Add(path);
        }
    }

    private void RunWhole(string folder, string path)
    {
        if (!whole.TryGetValue(folder, out var paths))
            whole[folder] = paths = [];
        paths.Add(path);
    }

    private async Task<bool> VersionsOnlyAsync(CancellationToken ct)
    {
        var was = await git.ShowAsync(mergeBase, $"{src}Directory.Packages.props", ct);
        var now = Path.Combine(Src, "Directory.Packages.props");
        return was is not null && File.Exists(now) && MutationSetup.VersionsOnly(was, await File.ReadAllTextAsync(now, ct));
    }

    private async Task<IReadOnlyList<string>> TargetsAsync(CancellationToken ct)
        => targets ??= await MutationSetup.TargetsAsync(runner, Scripts, Src, ct);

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
            _ => await RunProjectsAsync([.. projects.Select(project => (project, WholeArgs(project)))], ct),
        };
    }

    private async Task<int> EmptyAsync(string message)
    {
        await LineAsync(Notes, message);
        return options.Mode == MutationMode.Matrix ? await LinesAsync(PlanEntry.Json("changed", [])) : 0;
    }

    private Task<int> PrintAsync(IEnumerable<IReadOnlyList<string>> runs) => LinesAsync([.. runs.SelectMany(args => args)]);

    private async Task<int> LinesAsync(params IReadOnlyList<string> lines)
    {
        foreach (var line in lines)
            await LineAsync(output, line);
        return 0;
    }

    private Task<int> MatrixAsync(List<string> runs, List<string> sinceRuns, int targetCount)
    {
        var entries = runs
            .Select(project => whole.TryGetValue(MutationSetup.FolderOf(project), out var paths)
                ? WholeEntry(project, $"{unseen}: {Joined(paths)}")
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

    private IReadOnlyList<string> LocalArgs(string project)
        => whole.ContainsKey(MutationSetup.FolderOf(project)) ? WholeArgs(project) : ScopedArgs(project);

    private List<string> WholeArgs(string project) => ["--project", Path.GetFileName(project), .. setup.Exclusions];

    private List<string> ScopedArgs(string project)
        => ["--project", Path.GetFileName(project), .. FilesOf(project).SelectMany(file => new[] { "-m", $"**/{file}" }), .. setup.Exclusions];

    private List<string> SinceArgs(string project)
        => ["--project", Path.GetFileName(project), $"--since:{mergeBase}", .. setup.Exclusions,
            .. FilesOf(project).SelectMany(file => new[] { "-m", $"!**/{file}" })];

    /// <summary>
    /// Runs the unit suite once, then <c>scripts/stryker-sweep.sh</c> over each project, one after another under the
    /// heavy lock, each with a <c>TMPDIR</c> of its own; the worst exit status wins.
    /// </summary>
    /// <param name="runs">Each project's csproj path and its arguments.</param>
    /// <param name="ct">A signal.</param>
    private async Task<int> RunProjectsAsync(IReadOnlyList<(string Project, IReadOnlyList<string> Args)> runs, CancellationToken ct)
    {
        var withLock = Path.Combine(Scripts, "with-lock.sh");
        await LineAsync(output, "== unit tests");
        if (await runner.RunAttachedAsync(withLock, ["heavy", "dotnet", "test", "--solution", "Anichron.slnx"], Src, new Dictionary<string, string>(), ct) != 0)
        {
            await LineAsync(error, "== unit tests failed: fix them before mutating; a failing test fails its project's Stryker run");
            return 1;
        }

        var temporary = Directory.CreateDirectory(Path.Combine(temporaryRoot, "mutation-changed." + Path.GetRandomFileName()));
        try
        {
            var worst = 0;
            foreach (var (project, args) in runs)
            {
                var name = Path.GetFileNameWithoutExtension(project);
                var own = temporary.CreateSubdirectory(name);
                await LineAsync(output, $"== {name}");
                var status = await runner.RunAttachedAsync(
                    withLock, ["heavy", Path.Combine(Scripts, "stryker-sweep.sh"), .. args], Src, new Dictionary<string, string> { ["TMPDIR"] = own.FullName }, ct);
                await LineAsync(output, $"== {name}: exit {status}");
                worst = Math.Max(worst, status);
            }

            return worst;
        }
        finally
        {
            temporary.Delete(recursive: true);
        }
    }
}
