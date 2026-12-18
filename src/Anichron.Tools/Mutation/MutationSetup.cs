using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Anichron.Tools.Processes;

namespace Anichron.Tools.Mutation;

/// <summary>What the repository's build and Stryker setup say a plan reads.</summary>
/// <param name="Exclusions">Stryker's arguments for <c>stryker-config.json</c>'s <c>mutate</c> list.</param>
/// <param name="Unread">The git pathspecs that leave out <c>since.ignore-changes-in</c>.</param>
/// <param name="SolutionFolders">The folder under <c>src/</c> of every project in the solution.</param>
internal sealed partial record MutationSetup(
    IReadOnlyList<string> Exclusions, IReadOnlyList<string> Unread, IReadOnlyList<string> SolutionFolders)
{
    public static MutationSetup Read(string src)
    {
        using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(src, "stryker-config.json")));
        var stryker = config.RootElement.GetProperty("stryker-config");
        string[] ignored = stryker.TryGetProperty("since", out var since) && since.TryGetProperty("ignore-changes-in", out var globs)
            ? [.. globs.EnumerateArray().Select(glob => glob.GetString()!)]
            : [];
        return new MutationSetup(
            [.. stryker.GetProperty("mutate").EnumerateArray().SelectMany(glob => new[] { "-m", glob.GetString()! })],
            [.. ignored.Select(glob => $":(exclude,glob)src/{glob}")],
            [.. XDocument.Load(Path.Combine(src, "Anichron.slnx")).Descendants("Project")
                .Select(project => FolderOf((string)project.Attribute("Path")!))]);
    }

    /// <summary>The csproj paths, relative to <paramref name="src"/>, of the mutation target projects.</summary>
    /// <param name="runner">Runs <c>scripts/mutation-targets.sh</c>.</param>
    /// <param name="scripts">The <c>scripts/</c> folder.</param>
    /// <param name="src">The <c>src/</c> folder.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="MutationStopException">The script failed or listed none.</exception>
    public static async Task<IReadOnlyList<string>> TargetsAsync(
        IProcessRunner runner, string scripts, string src, CancellationToken ct)
    {
        var result = await runner.RunAsync(Path.Combine(scripts, "mutation-targets.sh"), [src], src, ct);
        if (result.ExitCode != 0)
            throw new MutationStopException(result.StandardError.TrimEnd('\n'), 2);
        var targets = result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        return targets.Length > 0
            ? targets
            : throw new MutationStopException("scripts/mutation-targets.sh listed no projects", 2);
    }

    /// <summary>The first folder of <paramref name="path"/>.</summary>
    /// <param name="path">Relative to <c>src/</c>.</param>
    public static string FolderOf(string path) => path.Split('/')[0];

    /// <summary>Whether two <c>Directory.Packages.props</c> differ only in their package versions.</summary>
    /// <param name="was">One.</param>
    /// <param name="now">The other.</param>
    public static bool VersionsOnly(string was, string now) => WithoutVersions(was) == WithoutVersions(now);

    /// <summary><c>dotnet-stryker</c>'s version in a <c>.config/dotnet-tools.json</c>, if it names one.</summary>
    /// <param name="tools">The file's text, or <c>null</c> when there is none.</param>
    public static string? StrykerVersion(string? tools)
    {
        try
        {
            using var document = JsonDocument.Parse(tools ?? "");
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
