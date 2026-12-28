using System.IO.Enumeration;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Anichron.Tools.Mutation;

/// <summary>What the repository's build and Stryker setup say a plan reads.</summary>
/// <param name="Exclusions">Stryker's arguments for <c>stryker-config.json</c>'s <c>mutate</c> list.</param>
/// <param name="Unmutated">The git pathspecs that leave out the same files.</param>
/// <param name="Unread">The git pathspecs that leave out <c>since.ignore-changes-in</c>.</param>
/// <param name="SolutionFolders">The folder under <c>src/</c> of every project in the solution.</param>
/// <param name="TestInputs">
/// Each path or MSBuild glob under <c>src/</c> that a unit-test project's file includes, to the folders of the projects
/// those tests cover.
/// </param>
internal sealed partial record MutationSetup(
    IReadOnlyList<string> Exclusions,
    IReadOnlyList<string> Unmutated,
    IReadOnlyList<string> Unread,
    IReadOnlyList<string> SolutionFolders,
    IReadOnlyDictionary<string, IReadOnlyList<string>> TestInputs)
{
    /// <summary>The folders under <c>src/</c> that <paramref name="folder"/>'s project and its unit tests are built from, their own included.</summary>
    /// <param name="src">The checkout's <c>src/</c>.</param>
    /// <param name="folder">The project's folder.</param>
    public static IReadOnlyList<string> BuiltFrom(string src, string folder)
    {
        var folders = new List<string>();
        var open = new Queue<string>([folder, TestSubjects.TestsOf(folder)]);
        while (open.TryDequeue(out var next))
        {
            var project = Path.Combine(src, next, $"{next}.csproj");
            if (folders.Contains(next) || !File.Exists(project))
                continue;
            folders.Add(next);
            foreach (var reference in XDocument.Load(project).Descendants("ProjectReference"))
                open.Enqueue(Path.GetFileNameWithoutExtension(((string)reference.Attribute("Include")!).Replace('\\', '/')));
        }

        return folders;
    }

    /// <summary>What a run of <paramref name="folder"/>'s project and its unit tests is built from: the pinned tools and the sweep's script, the files directly in <c>src/</c>, the projects they are built from, and the files the tests include. A file a test opens by its path is not among them.</summary>
    /// <param name="src">The checkout's <c>src/</c>.</param>
    /// <param name="folder">The project's folder.</param>
    public IReadOnlyList<string> InputsOf(string src, string folder)
        => [".config/dotnet-tools.json", "global.json", "scripts/stryker-sweep.sh", $":(glob){MutationOptions.Src}*",
            .. BuiltFrom(src, folder).Select(built => MutationOptions.Src + built),
            .. TestInputs.Where(input => input.Value.Contains(folder)).Select(input => Pathspec(input.Key))];

    /// <summary>What the runs of all of <paramref name="folders"/>' projects are built from.</summary>
    /// <param name="src">The checkout's <c>src/</c>.</param>
    /// <param name="folders">The projects' folders.</param>
    public IReadOnlyList<string> InputsOf(string src, IEnumerable<string> folders) => [.. folders.SelectMany(folder => InputsOf(src, folder)).Distinct()];

    /// <summary>Stryker's arguments to mutate everything but <paramref name="files"/> and <see cref="Exclusions"/>.</summary>
    /// <param name="files">Relative to <c>src/</c>.</param>
    public IReadOnlyList<string> Without(IEnumerable<string> files)
        => [.. Exclusions, .. files.SelectMany(file => new[] { "-m", $"!**/{file}" })];

    /// <summary>The folders of the projects whose unit tests include <paramref name="path"/>. A <c>*</c> in an include matches a <c>/</c> too.</summary>
    /// <param name="path">Relative to <c>src/</c>.</param>
    public IReadOnlyList<string> TestedWith(string path)
        => [.. TestInputs.Where(input => FileSystemName.MatchesSimpleExpression(input.Key, path, ignoreCase: false)).SelectMany(input => input.Value)];

    /// <summary>The git pathspec of <paramref name="include"/>, a path or MSBuild glob under <c>src/</c>.</summary>
    /// <param name="include">A key of <see cref="TestInputs"/>.</param>
    public static string Pathspec(string include)
        => $":({(include.Contains('*', StringComparison.Ordinal) ? "glob" : "literal")}){MutationOptions.Src}{include}";

    public static MutationSetup Read(string src)
    {
        using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(src, "stryker-config.json")));
        var stryker = config.RootElement.GetProperty("stryker-config");
        string[] ignored = stryker.TryGetProperty("since", out var since) && since.TryGetProperty("ignore-changes-in", out var globs)
            ? [.. globs.EnumerateArray().Select(glob => glob.GetString()!)]
            : [];
        string[] projects = [.. XDocument.Load(Path.Combine(src, "Anichron.slnx")).Descendants("Project")
            .Select(project => (string)project.Attribute("Path")!)];
        string[] unmutated = [.. stryker.GetProperty("mutate").EnumerateArray().Select(glob => glob.GetString()!)];
        return new MutationSetup(
            [.. unmutated.SelectMany(glob => new[] { "-m", glob })],
            [.. unmutated.Select(glob => $":(exclude,glob)src/{glob[1..]}")],
            [.. ignored.Select(glob => $":(exclude,glob)src/{glob}")],
            [.. projects.Select(FolderOf)],
            projects.Select(project => (Path: project, Tested: TestSubjects.ProjectOf(project)))
                .Where(project => project.Tested is not null)
                .SelectMany(project => IncludedFiles(src, project.Path).Select(file => (File: file, project.Tested)))
                .GroupBy(input => input.File, input => input.Tested!, StringComparer.Ordinal)
                .ToDictionary(
                    files => files.Key, IReadOnlyList<string> (files) => [.. files.Distinct()], StringComparer.Ordinal));
    }

    private static IEnumerable<string> IncludedFiles(string src, string project)
        => XDocument.Load(Path.Combine(src, project)).Descendants()
            .Where(item => item.Name.LocalName is "None" or "Content" or "EmbeddedResource")
            .Select(item => (string?)item.Attribute("Include"))
            .OfType<string>()
            .Select(include => Path.GetRelativePath(src, Path.GetFullPath(Path.Combine(src, FolderOf(project), include.Replace('\\', '/')))));

    public static string FolderOf(string path) => path.Split('/')[0];

    /// <summary>Whether two <c>Directory.Packages.props</c> differ only in their package versions.</summary>
    /// <param name="was">One.</param>
    /// <param name="now">The other.</param>
    public static bool VersionsOnly(string was, string now) => WithoutVersions(was) == WithoutVersions(now);

    /// <summary><c>dotnet-stryker</c>'s version in a <c>.config/dotnet-tools.json</c>, if it names one.</summary>
    /// <param name="tools">The file's text, or <c>null</c> when there is none.</param>
    public static string? StrykerVersion(string? tools)
    {
        if (tools is null)
            return null;
        try
        {
            using var document = JsonDocument.Parse(tools);
            return document.RootElement.TryGetProperty("tools", out var all)
                && all.TryGetProperty("dotnet-stryker", out var stryker)
                && stryker.TryGetProperty("version", out var version)
                    ? version.GetString()
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string WithoutVersions(string packages)
        => string.Join('\n', packages.Split('\n').Select(line => PackageVersion().Replace(line, "$1\"", 1))).TrimEnd('\n');

    [GeneratedRegex(@"(<PackageVersion[^>]*\sVersion="")[^""]*""")]
    private static partial Regex PackageVersion();
}
