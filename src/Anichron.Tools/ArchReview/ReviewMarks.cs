using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.ArchReview;

/// <summary>The commit a review ended at.</summary>
/// <param name="Reference">Its ref: the review's date, then a number from the day's second review on.</param>
/// <param name="Commit">The commit's full sha.</param>
/// <param name="Date">The date.</param>
/// <param name="OfDay">Which review of the day it was, from 1.</param>
internal sealed record ReviewMark(string Reference, string Commit, DateOnly Date, int OfDay);

/// <summary>origin's review marks, oldest first; a review's number is its mark's place.</summary>
internal static partial class ReviewMarks
{
    public const string Prefix = "refs/arch-review/";

    private const string dateFormat = "yyyy-MM-dd";

    /// <summary>The marks among <paramref name="refs"/>, oldest first.</summary>
    /// <param name="refs">Ref names, each with its commit.</param>
    public static IReadOnlyList<ReviewMark> Of(IReadOnlyDictionary<string, string> refs)
        => [.. refs.Select(reference => Read(reference.Key, reference.Value)).OfType<ReviewMark>().OrderBy(mark => mark.Date).ThenBy(mark => mark.OfDay)];

    /// <summary>The mark of the review that ends at <paramref name="commit"/> on <paramref name="today"/>.</summary>
    /// <param name="marks">The marks so far.</param>
    /// <param name="commit">The commit's full sha.</param>
    /// <param name="today">The date.</param>
    public static ReviewMark Next(IReadOnlyList<ReviewMark> marks, string commit, DateOnly today)
    {
        var ofDay = marks.Where(mark => mark.Date == today).Select(mark => mark.OfDay).DefaultIfEmpty(0).Max() + 1;
        var suffix = ofDay == 1 ? "" : "." + ofDay.ToString(CultureInfo.InvariantCulture);
        return new ReviewMark(Prefix + today.ToString(dateFormat, CultureInfo.InvariantCulture) + suffix, commit, today, ofDay);
    }

    private static ReviewMark? Read(string reference, string commit)
    {
        var match = Mark().Match(reference);
        if (!DateOnly.TryParseExact(match.Groups["date"].Value, dateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            return null;
        var ofDay = match.Groups["n"] is { Success: true } n ? int.Parse(n.Value, CultureInfo.InvariantCulture) : 1;
        return new ReviewMark(reference, commit, date, ofDay);
    }

    [GeneratedRegex(@"\Arefs/arch-review/(?<date>[0-9]{4}-[0-9]{2}-[0-9]{2})([.-](?<n>[0-9]{1,4}))?\z")]
    private static partial Regex Mark();
}
