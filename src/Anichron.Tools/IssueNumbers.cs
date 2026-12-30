using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.Tools;

/// <summary>Reads the numbers of issues in the names people give their work.</summary>
internal static partial class IssueNumbers
{
    /// <summary>
    /// The issues a branch names: each run of numbers and dashes at its start or after a <c>/</c>, a leading date
    /// (<c>YYYY-MM-DD-</c>) left out.
    /// </summary>
    /// <param name="branch">The branch's name.</param>
    public static IEnumerable<int> OfBranch(string branch)
        => BranchNumbers().Matches(branch)
            .SelectMany(match => Date().Replace(match.Groups[1].Value, "", 1).Split('-', StringSplitOptions.RemoveEmptyEntries))
            .SelectMany(Read);

    /// <summary>The number <paramref name="digits"/> give, or none when it is too large for an issue's.</summary>
    /// <param name="digits">The digits.</param>
    public static IEnumerable<int> Read(string digits)
        => int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? [number] : [];

    [GeneratedRegex(@"(?:^|/)((?:[0-9]+-)+)")]
    private static partial Regex BranchNumbers();

    [GeneratedRegex(@"^[0-9]{4}-[0-9]{2}-[0-9]{2}-")]
    private static partial Regex Date();
}
