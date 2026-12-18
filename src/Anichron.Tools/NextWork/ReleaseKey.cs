using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.NextWork;

/// <summary>
/// Where a release label falls among the releases: <c>alpha</c>, <c>beta</c> and <c>rc</c> before 1.0, then each
/// <c>vX.Y</c> by version (docs/agents/triage-labels.md, "Release labels").
/// </summary>
internal static partial class ReleaseKey
{
    /// <summary>The label's major version, minor version and stage (alpha 0, beta 1, rc 2, the release 3).</summary>
    /// <param name="label">A label.</param>
    public static (int Major, int Minor, int Stage)? Of(string label) => label switch
    {
        "alpha" => (1, 0, 0),
        "beta" => (1, 0, 1),
        "rc" => (1, 0, 2),
        _ when Version().Match(label) is { Success: true } version => (
            int.Parse(version.Groups[1].Value, CultureInfo.InvariantCulture),
            int.Parse(version.Groups[2].Value, CultureInfo.InvariantCulture),
            3),
        _ => null,
    };

    [GeneratedRegex(@"\Av([0-9]+)\.([0-9]+)\z")]
    private static partial Regex Version();
}
