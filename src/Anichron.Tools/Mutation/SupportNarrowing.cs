using Anichron.Tools.Stryker.Runs;

namespace Anichron.Tools.Mutation;

/// <summary>
/// Narrows a change to test support files, the C# files of a unit test project that are no <c>*Tests.cs</c>, to the
/// source files with a mutant that only the affected tests kill, by the killer sets earlier runs recorded.
/// </summary>
/// <remarks>
/// <para>
/// Affected are the changed files and every file that uses one of them (<see cref="TestUse"/>). All of them count
/// together: a mutant killed by one test of each of two changed files may have lost both kills.
/// </para>
/// <para>
/// A source file's result is the newest of any recorded run, on any branch, that mutated its present text. One that left
/// a mutant undetected, or that names no test or a deleted one, is not usable, and no older one stands in for it. A file
/// without a usable result is selected too.
/// </para>
/// </remarks>
/// <param name="root">The checkout's top level.</param>
/// <param name="recorded">The recorded runs, oldest first.</param>
internal sealed class SupportNarrowing(string root, IReadOnlyList<MutationRun> recorded)
{
    private const string src = MutationOptions.Src;
    private readonly ILookup<string, FileResult> results
        = recorded.SelectMany(run => run.Steps).SelectMany(step => step.Results).ToLookup(result => result.File, StringComparer.Ordinal);

    private string Src => Path.Combine(root, "src");

    public static async Task<SupportNarrowing> ReadAsync(string root, IRunGit checkout, CancellationToken ct)
        => new(root, new RunStore(await checkout.CommonDirectoryAsync(ct)).Read().Runs);

    /// <summary>What a change to the unit tests of <paramref name="project"/> selects.</summary>
    /// <param name="project">The project's folder.</param>
    /// <param name="changed">The changed C# files of its unit test project that still exist, relative to <c>src/</c>.</param>
    /// <param name="changedSince">Those of <paramref name="changed"/> no earlier run has measured: a kill must depend on one of them.</param>
    public Narrowed Of(string project, IReadOnlyCollection<string> changed, IReadOnlyCollection<string> changedSince)
    {
        var use = TestUse.Read(Src, project);
        var support = changed.Where(file => !TestSubjects.IsTest(file)).ToList();
        var testsOf = changedSince.Where(file => !TestSubjects.IsTest(file)).ToDictionary(
            file => file, IReadOnlyList<string> (file) => [.. use.ReachedFrom([file]).Where(TestSubjects.IsTest)], StringComparer.Ordinal);
        var unknown = support.SelectMany(file => Unknown(use, file)).Distinct().ToList();
        if (unknown.Count > 0)
            return new Narrowed(project, testsOf, [], [], string.Join("; ", unknown));

        var affected = use.ReachedFrom(changed);
        var bySupport = use.ReachedFrom(support);
        var byChangedSince = use.ReachedFrom(changedSince);
        var weakened = new List<string>();
        var unmeasured = new List<string>();
        var sources = TestSubjects.FilesOf(Src, project);
        foreach (var file in sources.Order(StringComparer.Ordinal))
        {
            if (UsableSets(file) is not { } sets)
                unmeasured.Add(file);
            else if (sets.Any(set => affected.IsSupersetOf(set) && bySupport.Overlaps(set) && byChangedSince.Overlaps(set)))
                weakened.Add(file);
        }

        return unmeasured.Count == sources.Count
            ? new Narrowed(project, testsOf, [], [], $"no usable result of an earlier run is recorded for {project}")
            : new Narrowed(project, testsOf, weakened, unmeasured, null);
    }

    private static IEnumerable<string> Unknown(TestUse use, string file)
    {
        var reached = use.ReachedFrom([file]);
        if (reached.FirstOrDefault(use.ActsUnnamed) is { } unnamed)
            yield return $"{unnamed} can act on tests that do not name it";
        else if (!reached.Any(TestSubjects.IsTest))
            yield return $"no test names {file}";
    }

    /// <summary>The killer sets of <paramref name="file"/>'s usable result, their test files relative to <c>src/</c>, or <c>null</c> without one.</summary>
    /// <param name="file">A source file, relative to <c>src/</c>.</param>
    private List<List<string>>? UsableSets(string file)
    {
        var hash = KillerSets.Hash(File.ReadAllText(Path.Combine(Src, file)));
        return results[src + file].LastOrDefault(result => result.KillerSets?.Source == hash) is { HasUndetected: false } newest
            && newest.KillerSets!.Sets.All(set => set.Count > 0 && set.All(test => File.Exists(Path.Combine(root, test))))
                ? [.. newest.KillerSets.Sets.Select(set => set.Select(test => test[src.Length..]).ToList())]
                : null;
    }
}

/// <summary>What a change to a project's test support files selects. Every path is relative to <c>src/</c>.</summary>
/// <param name="Project">The project's folder.</param>
/// <param name="TestsOf">The <c>*Tests.cs</c> files that use each changed support file no earlier run has measured.</param>
/// <param name="Weakened">The source files with a mutant that only affected tests kill.</param>
/// <param name="Unmeasured">The source files without a usable result.</param>
/// <param name="Unknown">Why it cannot tell, or <c>null</c> when it can.</param>
internal sealed record Narrowed(
    string Project,
    IReadOnlyDictionary<string, IReadOnlyList<string>> TestsOf,
    IReadOnlyList<string> Weakened,
    IReadOnlyList<string> Unmeasured,
    string? Unknown)
{
    public IEnumerable<string> Files => Weakened.Concat(Unmeasured);

    /// <summary>What a run says of it.</summary>
    public IEnumerable<string> Lines()
    {
        if (Unknown is not null)
        {
            yield return $"test support of {Project} not narrowed: {Unknown}";
            yield break;
        }

        foreach (var (file, tests) in TestsOf)
            yield return $"narrowed {file} to the tests that use it: {string.Join(' ', tests)}";
        yield return $"{Project}, only tests the changes reach kill a mutant of: {(Weakened.Count == 0 ? "no file" : string.Join(' ', Weakened))}";
        if (Unmeasured.Count > 0)
            yield return $"{Project}, without a usable earlier result: {string.Join(' ', Unmeasured)}";
    }
}
