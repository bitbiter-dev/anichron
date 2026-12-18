using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Land;

/// <summary>
/// The PR shape (<c>.claude/docs/definition-of-done.md</c>, "PR shape") and the reason a raised bundle limit needs
/// (CLAUDE.md, "CI" under the UI).
/// </summary>
internal static partial class PullRequestShape
{
    public const string SizeLimit = "src/Anichron.UI/.size-limit.js";

    /// <summary>Why <paramref name="title"/> and <paramref name="body"/> break the PR shape, or <c>null</c>.</summary>
    /// <param name="title">The PR's title.</param>
    /// <param name="body">The PR's body.</param>
    public static string? Refusal(string title, string body)
    {
        var titled = Title().Match(title);
        if (!titled.Success)
            return $"the title '{title}' is not 'type(scope): … (#N)'";

        var lines = body.Replace("\r", "", StringComparison.Ordinal).Split('\n');
        var first = lines.FirstOrDefault(line => line.Trim().Length > 0) ?? "";
        var issues = Numbers(titled.Groups["issues"].Value);
        var closes = Closes().Match(first);
        var closed = closes.Success ? Numbers(first) : [];
        if (!issues.SetEquals(closed))
        {
            return issues.Count == 0
                ? "a body that closes an issue needs its number in the title: '… (#N)'"
                : $"the body starts '{first}', not 'Closes {string.Join(". Closes ", issues.Order().Select(n => $"#{n}"))}.'";
        }

        var headings = Headings(lines);
        return headings.FirstOrDefault() == "## Summary" && headings.Contains("## Done")
            ? null
            : "the body's first section is not ## Summary, or ## Done does not follow it";
    }

    /// <summary>Why a raised bundle limit is not explained, or <c>null</c>.</summary>
    /// <param name="before">The limits file on origin/master.</param>
    /// <param name="after">The limits file at HEAD.</param>
    /// <param name="body">The PR's body.</param>
    public static string? BundleRefusal(string? before, string? after, string body)
    {
        if (before is null || after is null)
            return null;
        var was = Limits(before);
        var raised = Limits(after).Where(limit => was.TryGetValue(limit.Key, out var old) && limit.Value > old).Select(limit => limit.Key).ToList();
        return raised.Count == 0 || body.Replace("\r", "", StringComparison.Ordinal).Split('\n').Any(line => Reason().IsMatch(line))
            ? null
            : $"it raises the bundle limit {string.Join(", ", raised)} with no 'Bundle limit raised: <why>' line in its body";
    }

    private static List<string> Headings(string[] lines)
    {
        var headings = new List<string>();
        var fenced = false;
        foreach (var line in lines)
        {
            if (Fence().IsMatch(line))
                fenced = !fenced;
            else if (!fenced && line.StartsWith("## ", StringComparison.Ordinal))
                headings.Add(line.TrimEnd());
        }

        return headings;
    }

    private static HashSet<int> Numbers(string text)
        => [.. Number().Matches(text).Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture))];

    private static Dictionary<string, double> Limits(string file)
    {
        var limits = new Dictionary<string, double>();
        foreach (var entry in Limit().Matches(file).Select(match => match.Groups))
            limits[entry["name"].Value] = double.Parse(entry["size"].Value, CultureInfo.InvariantCulture) * (entry["unit"].Value == "B" ? 1 : 1000);

        return limits;
    }

    [GeneratedRegex(@"^[a-z]+(\([a-z0-9,-]+\))?!?: \S.*?(?<issues> \(#\d+(, #\d+)*\))?$")]
    private static partial Regex Title();

    [GeneratedRegex(@"^Closes #\d+\.( Closes #\d+\.)*\s*$")]
    private static partial Regex Closes();

    [GeneratedRegex(@"#(\d+)")]
    private static partial Regex Number();

    [GeneratedRegex(@"^\s*```")]
    private static partial Regex Fence();

    [GeneratedRegex(@"name: '(?<name>[^']+)'[^}]*?limit: '(?<size>\d+(\.\d+)?) (?<unit>B|kB)'")]
    private static partial Regex Limit();

    [GeneratedRegex(@"^Bundle limit raised: \S")]
    private static partial Regex Reason();
}
