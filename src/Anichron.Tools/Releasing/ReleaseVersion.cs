using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Releasing;

/// <summary>A release's version, as its tag writes it (<c>scripts/release-version.sh</c>).</summary>
/// <param name="Major">X of <c>vX.Y.Z</c>.</param>
/// <param name="Minor">Y.</param>
/// <param name="Patch">Z.</param>
/// <param name="Label">A pre-release's label, or <c>null</c>.</param>
/// <param name="Number">Its number.</param>
internal sealed partial record ReleaseVersion(int Major, int Minor, int Patch, string? Label = null, int Number = 0)
{
    private const string alpha = "alpha";
    private const string beta = "beta";

    public string Tag => $"v{Major}.{Minor}.{Patch}{(Label is null ? "" : $"-{Label}.{Number}")}";

    /// <summary>The version its images carry.</summary>
    public string Images => Tag[1..];

    public bool IsAlpha => Label == alpha;

    /// <summary>The label no open issue may have, or <c>null</c>.</summary>
    public string? GateLabel => this switch
    {
        { IsFirstBeta: true } => alpha,
        { IsFirstStable: true } => beta,
        _ => null,
    };

    public bool IsFirstBeta => Tag == "v1.0.0-beta.1";

    public bool IsFirstStable => Tag == "v1.0.0";

    private (int, int, int, bool, string?, int) Order => (Major, Minor, Patch, Label is null, Label, Number);

    public static ReleaseVersion? Parse(string tag)
    {
        var match = Pattern().Match(tag);
        if (!match.Success)
            return null;
        int[] numbers = [.. match.Groups["n"].Captures.Select(capture => int.Parse(capture.Value, CultureInfo.InvariantCulture))];
        return match.Groups["label"] is { Success: true } label
            ? new ReleaseVersion(numbers[0], numbers[1], numbers[2], label.Value, numbers[3])
            : new ReleaseVersion(numbers[0], numbers[1], numbers[2]);
    }

    /// <summary>The versions that can follow the newest of <paramref name="tags"/>, each with what it means.</summary>
    /// <param name="tags">Every tag; one that is no release's counts for nothing.</param>
    /// <exception cref="ToolStopException">The newest has a label the wizard doesn't know.</exception>
    public static IReadOnlyList<(ReleaseVersion Version, string Meaning)> Next(IEnumerable<string> tags)
    {
        var newest = tags.Select(Parse).OfType<ReleaseVersion>().OrderBy(version => version.Order).LastOrDefault()
            ?? new ReleaseVersion(1, 0, 0, alpha);
        return newest.Label switch
        {
            alpha =>
            [
                (newest with { Number = newest.Number + 1 }, "another dry run of the release path, not for use"),
                (newest with { Label = beta, Number = 1 }, "the first beta"),
            ],
            beta =>
            [
                (newest with { Number = newest.Number + 1 }, "another beta"),
                (newest with { Label = null, Number = 0 }, "the stable release"),
            ],
            null =>
            [
                (new(newest.Major + 1, 0, 0), "major: an upgrade needs manual action, a configuration change, or gives up something people made"),
                (new(newest.Major, newest.Minor + 1, 0), "minor: new features"),
                (newest with { Patch = newest.Patch + 1 }, "patch: fixes only"),
            ],
            _ => throw new ToolStopException($"the newest release tag, {newest.Tag}, is no alpha, beta or stable release"),
        };
    }

    [GeneratedRegex(@"\Av(?<n>0|[1-9][0-9]{0,8})\.(?<n>0|[1-9][0-9]{0,8})\.(?<n>0|[1-9][0-9]{0,8})(-(?<label>[a-z]+)\.(?<n>[1-9][0-9]{0,8}))?\z")]
    private static partial Regex Pattern();
}
