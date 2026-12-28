using System.Xml.Linq;

namespace Anichron.Tools;

/// <summary>What the projects under <c>src/</c>, each named after its folder, are built from.</summary>
internal static class ProjectReferences
{
    /// <summary>The folders under <c>src/</c> that the projects in <paramref name="folders"/> are built from, their own included.</summary>
    /// <param name="src">The checkout's <c>src/</c>.</param>
    /// <param name="folders">The projects' folders; one without a project adds nothing.</param>
    public static IReadOnlyList<string> BuiltFrom(string src, IEnumerable<string> folders)
    {
        var built = new List<string>();
        var open = new Queue<string>(folders);
        while (open.TryDequeue(out var next))
        {
            var project = Path.Combine(src, next, $"{next}.csproj");
            if (built.Contains(next) || !File.Exists(project))
                continue;
            built.Add(next);
            foreach (var reference in XDocument.Load(project).Descendants("ProjectReference"))
                open.Enqueue(Path.GetFileNameWithoutExtension(((string)reference.Attribute("Include")!).Replace('\\', '/')));
        }

        return built;
    }

    /// <summary>Every unit test project's folder, in order.</summary>
    /// <param name="src">The checkout's <c>src/</c>.</param>
    public static IReadOnlyList<string> UnitTests(string src)
        => [.. Directory.EnumerateDirectories(src, "*.Tests.Unit").Select(folder => Path.GetFileName(folder)).Order(StringComparer.Ordinal)];

    /// <summary>The unit test projects built from any of <paramref name="changed"/>, in order.</summary>
    /// <param name="src">The checkout's <c>src/</c>.</param>
    /// <param name="changed">The changed projects' folders.</param>
    public static IReadOnlyList<string> UnitTestsOf(string src, IReadOnlyCollection<string> changed)
        => [.. UnitTests(src).Where(tests => BuiltFrom(src, [tests]).Intersect(changed).Any())];
}
