using System.Text.RegularExpressions;

namespace Anichron.Tools.Mutation;

/// <summary>Which files of a unit test project use which, by a search of their texts. It finds too much rather than too little.</summary>
/// <remarks>
/// A file uses another when its text holds, as a whole word, the name of a top-level type or an extension method that
/// one declares. Comments, strings and equal names in other namespaces count too. A top-level declaration starts its
/// line, as namespaces are file-scoped.
/// </remarks>
internal sealed partial class TestUse
{
    private const string attribute = "Attribute";
    private readonly Dictionary<string, TestFile> files;

    private TestUse(Dictionary<string, TestFile> files) => this.files = files;

    /// <summary>Reads the unit tests of <paramref name="project"/>.</summary>
    /// <param name="src">The checkout's <c>src/</c>.</param>
    /// <param name="project">The project they test.</param>
    public static TestUse Read(string src, string project)
        => new(TestSubjects.FilesOf(src, TestSubjects.TestsOf(project)).ToDictionary(
            file => file, file => Parse(File.ReadAllText(Path.Combine(src, file))), StringComparer.Ordinal));

    /// <summary><paramref name="changed"/> and every file that uses one of them, directly or through others.</summary>
    /// <param name="changed">Files of the project, relative to <c>src/</c>.</param>
    public IReadOnlySet<string> ReachedFrom(IEnumerable<string> changed)
    {
        var reached = new SortedSet<string>(changed, StringComparer.Ordinal);
        var open = new Queue<string>(reached);
        while (open.TryDequeue(out var next))
        {
            var names = files[next].Names;
            foreach (var (user, _) in files.Where(file => !reached.Contains(file.Key) && file.Value.Words.Overlaps(names)))
            {
                reached.Add(user);
                open.Enqueue(user);
            }
        }

        return reached;
    }

    /// <summary>
    /// Whether <paramref name="file"/> can act on files that do not name it: it declares no top-level type, or holds a
    /// <c>global using</c>, an assembly attribute, a module initializer or an extension block.
    /// </summary>
    /// <param name="file">A file of the project, relative to <c>src/</c>.</param>
    public bool ActsUnnamed(string file) => files[file].ActsUnnamed;

    private static TestFile Parse(string text)
    {
        var types = Matches(TopLevelType(), text).ToList();
        var attributes = types.Where(name => name.EndsWith(attribute, StringComparison.Ordinal)).Select(name => name[..^attribute.Length]);
        return new TestFile(
            [.. Word().Matches(text).Select(word => word.Value)],
            [.. types, .. attributes, .. Matches(ExtensionMethod(), text)],
            types.Count == 0 || Unnamed().IsMatch(text));
    }

    private static IEnumerable<string> Matches(Regex declaration, string text) => declaration.Matches(text).Select(match => match.Groups[1].Value);

    [GeneratedRegex(@"\w+")]
    private static partial Regex Word();

    [GeneratedRegex(
        @"^(?:\[.*\]\s*)?(?:(?:public|internal|file|sealed|abstract|static|partial|readonly|ref|unsafe|new)\s+)*"
        + @"(?:(?:record\s+class|record\s+struct|class|struct|interface|enum|record)\s+(\w+)|delegate\s.*?\s(?<1>\w+)(?:<[^()]*>)?\()",
        RegexOptions.Multiline)]
    private static partial Regex TopLevelType();

    [GeneratedRegex(@"\b(\w+)\s*(?:<[^()]*>)?\s*\(\s*(?:\[[^\]]*\]\s*)?this\s")]
    private static partial Regex ExtensionMethod();

    [GeneratedRegex(@"^\s*(?:global\s+using\b|\[\s*(?:assembly|module)\s*:|\[\s*ModuleInitializer\b|extension\s*[<(])", RegexOptions.Multiline)]
    private static partial Regex Unnamed();

    /// <summary>What the search reads from one file.</summary>
    /// <param name="Words">Every word of its text.</param>
    /// <param name="Names">What it declares that another file names to use it.</param>
    /// <param name="ActsUnnamed">Whether it can act without being named.</param>
    private sealed record TestFile(HashSet<string> Words, HashSet<string> Names, bool ActsUnnamed);
}
