namespace Anichron.Tools.Stryker;

/// <summary>
/// The per-project reports of a backend mutation run in CI: the artifact each project job uploads, the one place its
/// name is spelled, and where <c>actions/download-artifact</c> puts it.
/// </summary>
internal static class ProjectReports
{
    private const string prefix = "mutation-part-";

    /// <summary>The report's file name, in a project's artifact and in its download.</summary>
    public const string FileName = "mutation-report.json";

    /// <summary>The pattern that downloads every project's artifact.</summary>
    public const string Pattern = $"{prefix}*";

    /// <summary>The artifact of the planned run <paramref name="name"/>.</summary>
    /// <param name="name">The plan entry's name.</param>
    public static string Artifact(string name) => prefix + name;

    /// <summary>
    /// Where each run's report lands under <paramref name="parts"/>: its artifact's folder, except that a download
    /// matching one artifact extracts it into <paramref name="parts"/> itself.
    /// </summary>
    /// <param name="parts">Where the artifacts were downloaded.</param>
    /// <param name="names">The planned runs' names.</param>
    public static IEnumerable<(string Name, string Report)> Located(string parts, IReadOnlyList<string> names)
        => names.Select(name => (name, names.Count == 1 ? Path.Combine(parts, FileName) : Path.Combine(parts, Artifact(name), FileName)));

    /// <summary>Whether a download that should have matched several artifacts matched one, whose folder names no run.</summary>
    /// <param name="parts">Where the artifacts were downloaded.</param>
    /// <param name="planned">How many runs were planned.</param>
    public static bool ArrivedAlone(string parts, int planned) => planned > 1 && File.Exists(Path.Combine(parts, FileName));

    /// <summary>The names as <c>name=value</c> lines for <c>$GITHUB_OUTPUT</c>.</summary>
    public static IEnumerable<string> Lines() => [$"parts={Pattern}"];
}
