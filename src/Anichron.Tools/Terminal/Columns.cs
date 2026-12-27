using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Terminal;

/// <summary>How many columns a text takes on a terminal.</summary>
internal static partial class Columns
{
    private const char emojiStyle = '\ufe0f';

    /// <summary>What Unicode joins to the letter before, but a terminal gives its own column: the halfwidth voicing marks and the Thai and Lao SARA AM.</summary>
    private const string ownColumn = "\uff9e\uff9f\u0e33\u0eb3";

    /// <summary>
    /// The characters two columns wide, as the first of a range and the first after it: Unicode's East Asian Width
    /// <c>W</c> and <c>F</c>, unassigned gaps joined, and the letters of a flag.
    /// </summary>
    private static ReadOnlySpan<int> Wide => [
        0x1100, 0x1160, 0x231a, 0x231c, 0x2329, 0x232b, 0x23e9, 0x23ed, 0x23f0, 0x23f1, 0x23f3, 0x23f4,
        0x25fd, 0x25ff, 0x2614, 0x2616, 0x2630, 0x2638, 0x2648, 0x2654, 0x267f, 0x2680, 0x268a, 0x2690,
        0x2693, 0x2694, 0x26a1, 0x26a2, 0x26aa, 0x26ac, 0x26bd, 0x26bf, 0x26c4, 0x26c6, 0x26ce, 0x26cf,
        0x26d4, 0x26d5, 0x26ea, 0x26eb, 0x26f2, 0x26f4, 0x26f5, 0x26f6, 0x26fa, 0x26fb, 0x26fd, 0x26fe,
        0x2705, 0x2706, 0x270a, 0x270c, 0x2728, 0x2729, 0x274c, 0x274d, 0x274e, 0x274f, 0x2753, 0x2756,
        0x2757, 0x2758, 0x2795, 0x2798, 0x27b0, 0x27b1, 0x27bf, 0x27c0, 0x2b1b, 0x2b1d, 0x2b50, 0x2b51,
        0x2b55, 0x2b56, 0x2e80, 0x303f, 0x3041, 0x3248, 0x3250, 0xa4c7, 0xa960, 0xa97d, 0xac00, 0xd7a4,
        0xf900, 0xfada, 0xfe10, 0xfe1a, 0xfe30, 0xfe6c, 0xff01, 0xff61, 0xffe0, 0xffe7, 0x16fe0, 0x1b2fc,
        0x1d300, 0x1d377, 0x1f004, 0x1f005, 0x1f0cf, 0x1f0d0, 0x1f18e, 0x1f18f, 0x1f191, 0x1f19b, 0x1f1e6, 0x1f321,
        0x1f32d, 0x1f336, 0x1f337, 0x1f37d, 0x1f37e, 0x1f394, 0x1f3a0, 0x1f3cb, 0x1f3cf, 0x1f3d4, 0x1f3e0, 0x1f3f1,
        0x1f3f4, 0x1f3f5, 0x1f3f8, 0x1f43f, 0x1f440, 0x1f441, 0x1f442, 0x1f4fd, 0x1f4ff, 0x1f53e, 0x1f54b, 0x1f54f,
        0x1f550, 0x1f568, 0x1f57a, 0x1f57b, 0x1f595, 0x1f597, 0x1f5a4, 0x1f5a5, 0x1f5fb, 0x1f650, 0x1f680, 0x1f6c6,
        0x1f6cc, 0x1f6cd, 0x1f6d0, 0x1f6d3, 0x1f6d5, 0x1f6e0, 0x1f6eb, 0x1f6ed, 0x1f6f4, 0x1f6fd, 0x1f7e0, 0x1f7f1,
        0x1f90c, 0x1f93b, 0x1f93c, 0x1f946, 0x1f947, 0x1fa00, 0x1fa70, 0x1faf9, 0x20000, 0x3fffe,
    ];

    /// <summary>Each character a reader sees, and each colour code, in turn, with its columns; a colour code takes none.</summary>
    /// <param name="text">The text.</param>
    public static IEnumerable<(string Text, int Columns)> OfEach(string text)
    {
        for (var at = 0; at < text.Length;)
        {
            var element = ControlSequence().Match(text, at) is { Success: true } code ? code.Value : StringInfo.GetNextTextElement(text, at);
            yield return (element, Of(element));
            at += element.Length;
        }
    }

    private static int Of(string element)
    {
        Rune.DecodeFromUtf16(element, out var first, out _);
        if (Rune.GetUnicodeCategory(first) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format or UnicodeCategory.Control)
            return 0;
        var joinedLetters = element.Skip(1).Count(ownColumn.Contains);
        return (IsWide(first.Value) || element.Contains(emojiStyle) ? 2 : 1) + joinedLetters;
    }

    /// <summary>Whether a range holds the character: a search ends on or, as a complement, right after its even start.</summary>
    /// <param name="character">The character.</param>
    private static bool IsWide(int character) => int.IsEvenInteger(Wide.BinarySearch(character));

    [GeneratedRegex(@"\G\u001b\[[0-?]*[ -/]*[@-~]")]
    private static partial Regex ControlSequence();
}
