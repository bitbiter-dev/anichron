using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Tests.Unit.Terminal;

/// <summary>A terminal's screen and what it scrolled off: it wraps a row only once the character after a full one comes, and takes a count of 0 as 1, as a real one does. It knows only the wide characters it lists, and refuses a clear that tmux takes for one of the whole screen, which it keeps in its history.</summary>
/// <param name="width">Its columns.</param>
/// <param name="height">Its rows.</param>
internal sealed partial class Screen(int width, int height = 24)
{
    private static readonly string[] wideOnes = ["写", "⺀", "✅", "😀"];

    private readonly List<string[]> cells = [new string[width]];
    private int top;
    private int row;
    private int column;

    /// <summary>Every row, the ones scrolled off included.</summary>
    public IEnumerable<string> Rows => cells.Select(line => string.Concat(line).TrimEnd());

    public (int Row, int Column) Cursor => (row, column);

    public void Write(string text)
    {
        while (text.Length > 0)
        {
            var length = Escape().Match(text) is { Success: true } escape ? Do(escape) : Show(StringInfo.GetNextTextElement(text));
            text = text[length..];
        }
    }

    private int Do(Match escape)
    {
        var count = int.TryParse(escape.Groups[1].Value, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : 1;
        switch (escape.Groups[2].Value)
        {
            case "A":
                row -= count;
                row.Should().BeGreaterThanOrEqualTo(top, "the line never draws above its prompt, nor above the screen");
                break;
            case "G":
                column = count - 1;
                break;
            case "H":
                (row, column) = (0, 0);
                break;
            case "J" when count == 2:
                cells.ForEach(Array.Clear);
                break;
            case "J":
                (row, column).Should().NotBe((top, 0), "tmux keeps a screen cleared from its first cell in its history");
                Array.Clear(cells[row], column, width - column);
                cells.RemoveRange(row + 1, cells.Count - row - 1);
                break;
            case "m" or "h" or "l":
                break;
            default:
                throw new InvalidOperationException($"unknown escape {escape.Value}");
        }

        return escape.Length;
    }

    private int Show(string element)
    {
        if (element is "\r" or "\n" or "\r\n")
        {
            column = 0;
            if (element != "\r")
                Down();
            return element.Length;
        }

        var wide = wideOnes.Contains(element);
        if (column + (wide ? 2 : 1) > width)
        {
            column = 0;
            Down();
        }

        cells[row][column++] = element;
        if (wide)
            cells[row][column++] = "";
        return element.Length;
    }

    private void Down()
    {
        if (++row == cells.Count)
            cells.Add(new string[width]);
        top = Math.Max(top, row - height + 1);
    }

    [GeneratedRegex(@"\A\u001b\[\??(\d*)([A-Zhlm])")]
    private static partial Regex Escape();
}
