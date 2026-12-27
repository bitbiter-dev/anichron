using System.Text.RegularExpressions;

namespace Anichron.Tools.Mutation;

/// <summary>Which project a test covers, and which of its source files a test class names.</summary>
internal static partial class TestSubjects
{
    /// <summary>What a test file's name ends with.</summary>
    public const string TestSuffix = "Tests.cs";

    private const string unitTests = ".Tests.Unit";

    /// <summary>Whether <paramref name="path"/> is named as a test file; any other C# file of a unit test project is test support.</summary>
    /// <param name="path">A path in a unit test project.</param>
    public static bool IsTest(string path) => path.EndsWith(TestSuffix, StringComparison.Ordinal);

    /// <summary><c>&lt;Name&gt;</c> for a path in <c>&lt;Name&gt;.Tests.Unit</c>, else <c>null</c>.</summary>
    /// <param name="path">Relative to <c>src/</c>.</param>
    public static string? ProjectOf(string path)
    {
        var parts = path.Split($"{unitTests}/", 2);
        return parts.Length == 2 ? parts[0] : null;
    }

    /// <summary>The folder of <paramref name="project"/>'s own unit tests.</summary>
    /// <param name="project">The project's folder.</param>
    public static string TestsOf(string project) => project + unitTests;

    /// <summary>The source file <paramref name="test"/>, a <c>*Tests.cs</c> of <paramref name="project"/>'s, is named after (<see cref="SubjectOf"/>).</summary>
    /// <param name="src">The <c>src/</c> folder.</param>
    /// <param name="project">The project's folder under it.</param>
    /// <param name="test">The test file's path.</param>
    /// <param name="deleted">The project's deleted files that may still be named, relative to <paramref name="src"/>.</param>
    public static string? OfTest(string src, string project, string test, IReadOnlyList<string> deleted)
        => SubjectOf(src, project, Path.GetFileName(test)[..^TestSuffix.Length], deleted);

    /// <summary>
    /// The one source file in <paramref name="project"/> named <paramref name="name"/>, else the one declaring that
    /// type, else the one named after its longest leading CamelCase part; <c>null</c> when none or several. Each name
    /// is looked for among the living files, then among <paramref name="deleted"/>.
    /// </summary>
    /// <param name="src">The <c>src/</c> folder.</param>
    /// <param name="project">The project's folder under it.</param>
    /// <param name="name">The test class's name without <c>Tests</c>.</param>
    /// <param name="deleted">The project's deleted files that may still be named, relative to <paramref name="src"/>.</param>
    /// <returns>The file, relative to <paramref name="src"/>.</returns>
    public static string? SubjectOf(string src, string project, string name, IReadOnlyList<string> deleted)
    {
        var sources = FilesOf(src, project);
        var match = Named(sources, deleted, name);
        if (match.Count == 0)
            match = [.. sources.Where(file => Declares(Path.Combine(src, file), name))];
        var stem = name;
        while (match.Count == 0)
        {
            var shorter = LastCamelCasePart().Replace(stem, "");
            if (shorter.Length == 0 || shorter == stem)
                break;
            stem = shorter;
            match = Named(sources, deleted, stem);
        }

        return match.Count == 1 ? match[0] : null;
    }

    /// <summary>The C# files of <paramref name="project"/>, relative to <paramref name="src"/>, its build output left out.</summary>
    /// <param name="src">The <c>src/</c> folder.</param>
    /// <param name="project">The project's folder under it.</param>
    public static List<string> FilesOf(string src, string project)
        => [.. Directory.EnumerateFiles(Path.Combine(src, project), "*.cs", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(src, file))
            .Where(file => !file.Split('/').Intersect(["obj", "bin"]).Any())];

    private static List<string> Named(List<string> sources, IReadOnlyList<string> deleted, string name)
        => Named(sources, name) is [_, ..] living ? living : Named(deleted, name);

    private static List<string> Named(IReadOnlyList<string> sources, string name)
        => [.. sources.Where(file => Path.GetFileName(file) == $"{name}.cs")];

    private static bool Declares(string file, string name)
        => File.ReadLines(file).Any(line => Regex.IsMatch(
            line, $"(class|record|struct|interface)[ \\t]+{Regex.Escape(name)}([^A-Za-z0-9_]|$)", RegexOptions.None, TimeSpan.FromSeconds(1)));

    [GeneratedRegex("[A-Z][a-z0-9]*$")]
    private static partial Regex LastCamelCasePart();
}
