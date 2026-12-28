namespace Anichron.Tools.Mutation;

/// <summary>What a retest does about each changed file; its paths are relative to the checkout.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>A C# file in a target project is retested whole; a deleted one has no mutants.</item>
/// <item>
/// A <c>*Tests.cs</c> runs its project's unit tests, and is left out unless the source file it names
/// (<see cref="TestSubjects"/>) is retested. Beside a test support file the branch changed before, it has the source
/// files retested whose kills the two can weaken together.
/// </item>
/// <item>
/// Any other C# file in a target project's unit test project runs them, and has the source files retested whose kills
/// it can weaken (<see cref="SupportNarrowing"/>). What the branch changed before counts as affected, but a kill must
/// depend on a change since the earlier run, which measured the rest.
/// </item>
/// <item>
/// One of those that cannot be narrowed or is deleted, any other file there, or one the tests include, runs them and is
/// left out as test support; a project or lock file is not among these.
/// </item>
/// <item>Anything else is refused: it can change any earlier result.</item>
/// </list>
/// </remarks>
/// <param name="Files">The files it retests.</param>
/// <param name="Tested">The folders of the projects whose tests changed.</param>
/// <param name="TestsLeftOut">The changed tests whose subject it does not retest.</param>
/// <param name="Support">The changed test support files it leaves out.</param>
/// <param name="Refused">The files it cannot cover.</param>
/// <param name="Narrowings">What each project's changed test support files selected, or why that cannot be told.</param>
internal sealed record RetestScope(
    IReadOnlyCollection<string> Files,
    IReadOnlyCollection<string> Tested,
    IReadOnlyList<string> TestsLeftOut,
    IReadOnlyCollection<string> Support,
    IReadOnlyCollection<string> Refused,
    IReadOnlyList<Narrowed> Narrowings)
{
    /// <summary>The scope of a retest of <paramref name="paths"/>.</summary>
    /// <param name="root">The checkout's top level.</param>
    /// <param name="setup">Its setup.</param>
    /// <param name="targets">The target projects' folders.</param>
    /// <param name="paths">The changed files and those with an undetected mutant.</param>
    /// <param name="carried">The changed tests an earlier retest left out.</param>
    /// <param name="onBranch">The C# files changed since the merge-base. A carried test may still name a deleted one.</param>
    /// <param name="narrowing">Narrows changed test support files.</param>
    public static RetestScope Of(
        string root,
        MutationSetup setup,
        IReadOnlyList<string> targets,
        IEnumerable<string> paths,
        IEnumerable<string> carried,
        IReadOnlyList<string> onBranch,
        SupportNarrowing narrowing)
    {
        var src = Path.Combine(root, "src");
        var files = Sorted([]);
        var tested = Sorted([]);
        var tests = Sorted(carried);
        var support = Sorted([]);
        var refused = Sorted([]);
        var deleted = onBranch.Where(path => !Exists(path)).Select(path => path[MutationOptions.Src.Length..]).ToList();
        var changedSince = new List<string>();
        foreach (var path in Sorted(paths))
        {
            var relative = Path.GetRelativePath(src, Path.Combine(root, path));
            var readers = ReadersOf(relative, setup).Intersect(targets).ToList();
            tested.UnionWith(readers);
            if (targets.Contains(MutationSetup.FolderOf(relative)) && relative.EndsWith(".cs", StringComparison.Ordinal))
            {
                if (Exists(path))
                    files.Add(path);
                else
                    deleted.Add(relative);
            }
            else if (readers.Count == 0)
            {
                refused.Add(path);
            }
            else
            {
                (IsTest(relative) ? tests : support).Add(path);
                if (readers is [var reader] && reader == TestSubjects.ProjectOf(relative) && relative.EndsWith(".cs", StringComparison.Ordinal) && Exists(path))
                    changedSince.Add(relative);
            }
        }

        var narrowings = new List<Narrowed>();
        foreach (var changes in changedSince.GroupBy(path => TestSubjects.ProjectOf(path)!))
        {
            var branch = onBranch.Where(Exists).Select(path => path[MutationOptions.Src.Length..]).Where(path => TestSubjects.ProjectOf(path) == changes.Key);
            var narrowed = narrowing.Of(changes.Key, [.. branch.Union(changes)], [.. changes]);
            if (changes.All(TestSubjects.IsTest))
            {
                if (narrowed.Weakened.Count == 0)
                    continue;
                narrowed = narrowed with { Unmeasured = [] };
            }

            narrowings.Add(narrowed);
            files.UnionWith(narrowed.Files.Select(file => MutationOptions.Src + file));
            if (narrowed.Unknown is null)
                support.ExceptWith(changes.Select(file => MutationOptions.Src + file));
        }

        tests.RemoveWhere(test => SubjectOf(test) is { } subject && files.Contains(subject));
        return new RetestScope(files, tested, [.. tests], support, refused, narrowings);

        bool Exists(string path) => File.Exists(Path.Combine(root, path));

        string? SubjectOf(string test)
        {
            var project = TestSubjects.ProjectOf(test[MutationOptions.Src.Length..])!;
            return TestSubjects.OfTest(src, project, test, deleted.FindAll(file => MutationSetup.FolderOf(file) == project)) is { } subject
                ? MutationOptions.Src + subject
                : null;
        }
    }

    /// <summary>The files of <see cref="Files"/> in a project, relative to <c>src/</c>.</summary>
    /// <param name="folder">The project's folder.</param>
    public IEnumerable<string> FilesOf(string folder)
        => Files.Select(file => file[MutationOptions.Src.Length..]).Where(file => MutationSetup.FolderOf(file) == folder);

    /// <summary>The projects whose unit tests a file belongs to or is included by; none for a project or lock file.</summary>
    /// <param name="path">Relative to <c>src/</c>.</param>
    /// <param name="setup">The setup.</param>
    private static IEnumerable<string> ReadersOf(string path, MutationSetup setup)
    {
        if (path.EndsWith(".csproj", StringComparison.Ordinal) || Path.GetFileName(path) == "packages.lock.json")
            return [];
        var including = setup.TestedWith(path);
        return TestSubjects.ProjectOf(path) is { } project ? including.Union([project]) : including;
    }

    private static bool IsTest(string path)
        => TestSubjects.ProjectOf(path) is not null && TestSubjects.IsTest(path);

    private static SortedSet<string> Sorted(IEnumerable<string> paths) => new(paths, StringComparer.Ordinal);
}
