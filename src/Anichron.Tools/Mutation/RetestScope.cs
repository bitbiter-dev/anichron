namespace Anichron.Tools.Mutation;

/// <summary>What a retest does about each changed file; its paths are relative to the checkout.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>A C# file in a target project is retested whole; a deleted one has no mutants.</item>
/// <item>
/// A <c>*Tests.cs</c> runs its project's unit tests, and is left out unless the source file it names
/// (<see cref="TestSubjects"/>) is retested.
/// </item>
/// <item>
/// Any other file in a target project's unit test project, or one its tests include, runs them and is left out as
/// test support; a project or lock file is not among these.
/// </item>
/// <item>Anything else is refused: it can change any earlier result.</item>
/// </list>
/// </remarks>
/// <param name="Files">The files it retests.</param>
/// <param name="Tested">The folders of the projects whose tests changed.</param>
/// <param name="TestsLeftOut">The changed tests whose subject it does not retest.</param>
/// <param name="Support">The changed test support files.</param>
/// <param name="Refused">The files it cannot cover.</param>
internal sealed record RetestScope(
    IReadOnlyCollection<string> Files,
    IReadOnlyCollection<string> Tested,
    IReadOnlyList<string> TestsLeftOut,
    IReadOnlyCollection<string> Support,
    IReadOnlyCollection<string> Refused)
{
    /// <summary>The scope of a retest of <paramref name="paths"/>.</summary>
    /// <param name="root">The checkout's top level.</param>
    /// <param name="setup">Its setup.</param>
    /// <param name="targets">The target projects' folders.</param>
    /// <param name="paths">The changed files and those with an undetected mutant.</param>
    /// <param name="carried">The changed tests an earlier retest left out.</param>
    /// <param name="gone">The C# files deleted before those changes, which a carried test may still name.</param>
    public static RetestScope Of(
        string root, MutationSetup setup, IReadOnlyList<string> targets, IEnumerable<string> paths, IEnumerable<string> carried, IEnumerable<string> gone)
    {
        var src = Path.Combine(root, "src");
        var files = Sorted([]);
        var tested = Sorted([]);
        var tests = Sorted(carried);
        var support = Sorted([]);
        var refused = Sorted([]);
        var deleted = gone.Select(path => path[MutationOptions.Src.Length..]).ToList();
        foreach (var path in Sorted(paths))
        {
            var relative = Path.GetRelativePath(src, Path.Combine(root, path));
            var readers = ReadersOf(relative, setup).Intersect(targets).ToList();
            tested.UnionWith(readers);
            if (targets.Contains(MutationSetup.FolderOf(relative)) && relative.EndsWith(".cs", StringComparison.Ordinal))
            {
                if (File.Exists(Path.Combine(root, path)))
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
            }
        }

        tests.RemoveWhere(test => SubjectOf(test) is { } subject && files.Contains(subject));
        return new RetestScope(files, tested, [.. tests], support, refused);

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
        => TestSubjects.ProjectOf(path) is not null && path.EndsWith(TestSubjects.TestSuffix, StringComparison.Ordinal);

    private static SortedSet<string> Sorted(IEnumerable<string> paths) => new(paths, StringComparer.Ordinal);
}
