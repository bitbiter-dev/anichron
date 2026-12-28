using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.ArchReview;

/// <summary>One entry of a milestone's order: an issue and a few words.</summary>
/// <param name="Issue">The issue's number.</param>
/// <param name="Words">The words after it.</param>
internal sealed record OrderEntry(int Issue, string Words)
{
    /// <summary>The entry's line in the order.</summary>
    public string Line => $"- #{Issue.ToString(CultureInfo.InvariantCulture)} {Words}";
}

/// <summary>
/// A milestone description's order (<c>.claude/docs/design-process.md</c>, "Milestone orders"): after the line
/// <c>Order:</c>, a heading per release label, each followed by its entries.
/// </summary>
internal static partial class MilestoneOrder
{
    private const string start = "Order:";

    /// <summary>
    /// <paramref name="description"/> with <paramref name="entries"/> first under <paramref name="release"/>'s heading,
    /// which is added at its place among the releases when the order lacks it. An entry the order already has stays
    /// where it is. <c>null</c> when the description has no order.
    /// </summary>
    /// <param name="description">The milestone's description.</param>
    /// <param name="release">The release label.</param>
    /// <param name="entries">The entries, in the sequence to work them.</param>
    public static string? WithNext(string description, string release, IReadOnlyList<OrderEntry> entries)
    {
        var lines = description.ReplaceLineEndings("\n").Split('\n').ToList();
        var order = lines.FindIndex(line => line.Trim() == start);
        if (order < 0)
            return null;

        var known = lines.Skip(order).Select(line => Entry().Match(line)).Where(match => match.Success)
            .Select(match => int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture)).ToHashSet();
        var added = entries.Where(entry => !known.Contains(entry.Issue)).Select(entry => entry.Line).ToList();
        if (added.Count == 0)
            return description;

        var key = ReleaseKey.Of(release);
        var heading = lines.FindIndex(order, line => KeyOf(line) == key);
        if (heading != -1)
        {
            lines.InsertRange(heading + 1, added);
            return string.Join('\n', lines);
        }

        added.Insert(0, release[0] == 'v' ? release : $"{char.ToUpperInvariant(release[0])}{release[1..]}");
        var later = lines.FindIndex(order, line => KeyOf(line) is { } other && Math.Sign(other.CompareTo(key!.Value)) == 1);
        if (later != -1)
        {
            lines.InsertRange(later, [.. added, ""]);
            return string.Join('\n', lines);
        }

        return $"{string.Join('\n', lines).TrimEnd()}\n\n{string.Join('\n', added)}";
    }

    /// <summary>The release a heading names, such as <c>Alpha, the beta gate</c>, or <c>null</c> for any other line.</summary>
    /// <param name="line">A line of the order.</param>
    private static (int Major, int Minor, int Stage)? KeyOf(string line) => ReleaseKey.Of(line.Split(',')[0].Trim().ToLowerInvariant());

    [GeneratedRegex(@"^- #([0-9]+)\b")]
    private static partial Regex Entry();
}
