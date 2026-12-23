using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Anichron.Tools.Mutation;

/// <summary>What the repository's build and Stryker setup say a plan reads.</summary>
/// <param name="Exclusions">Stryker's arguments for <c>stryker-config.json</c>'s <c>mutate</c> list.</param>
/// <param name="Unread">The git pathspecs that leave out <c>since.ignore-changes-in</c>.</param>
/// <param name="SolutionFolders">The folder under <c>src/</c> of every project in the solution.</param>
/// <param name="TestInputs">
/// Each path or MSBuild glob under <c>src/</c> that a unit-test project's file includes, to the folders of the projects
/// those tests cover.
/// </param>
internal sealed partial record MutationSetup(
    IReadOnlyList<string> Exclusions,
    IReadOnlyList<string> Unread,
    IReadOnlyList<string> SolutionFolders,
    IReadOnlyDictionary<string, IReadOnlyList<string>> TestInputs)
{
    public static MutationSetup Read(string src)
    {
        using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(src, "stryker-config.json")));
        var stryker = config.RootElement.GetProperty("stryker-config");
        string[] ignored = stryker.TryGetProperty("since", out var since) && since.TryGetProperty("ignore-changes-in", out var globs)
            ? [.. globs.EnumerateArray().Select(glob => glob.GetString()!)]
            : [];
        string[] projects = [.. XDocument.Load(Path.Combine(src, "Anichron.slnx")).Descendants("Project")
            .Select(project => (string)project.Attribute("Path")!)];
        return new MutationSetup(
            [.. stryker.GetProperty("mutate").EnumerateArray().SelectMany(glob => new[] { "-m", glob.GetString()! })],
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
