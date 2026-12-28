using System.Text;

namespace Anichron.Tools.Terminal;

/// <summary>A row of a view: a lead, and beside it a text that wraps under itself.</summary>
/// <param name="Lead">What it starts with.</param>
/// <param name="Text">The text.</param>
internal sealed record Row(string Lead, string Text)
{
    public static Row Blank => new("", "");
}

/// <summary>How a view is shown: painted over the one before on a terminal, or else added after it.</summary>
/// <param name="Ink">Colours it.</param>
/// <param name="Width">The terminal's width, in columns; <c>null</c> adds each view, unwrapped.</param>
internal sealed record Display(Ink Ink, Func<int>? Width)
{
    private const string clear = $"\u001b[H{LineEditor.ClearFromRowStart}";

    /// <summary>Adds each view, without colours.</summary>
    public static Display Log => new(new Ink(false), null);

    /// <summary>What shows a view.</summary>
    /// <param name="rows">Its rows.</param>
    public string Draw(IEnumerable<Row> rows)
        => (Width is null ? "\n" : clear) + string.Concat(rows.Select(row => $"{Wrapped(row.Lead, row.Text.Split(' '), " ")}\n"));

    /// <summary>A text that breaks only between its units, each further row under the first unit.</summary>
    /// <param name="lead">What it starts with.</param>
    /// <param name="units">What is never broken.</param>
    /// <param name="gap">The blanks between two units on one row.</param>
    public string Wrapped(string lead, IEnumerable<string> units, string gap)
    {
        var width = Width?.Invoke() ?? int.MaxValue;
        var start = Columns.OfEach(lead).Sum(each => each.Columns);
        var (text, column) = (new StringBuilder(lead), start);
        foreach (var unit in units)
        {
            var cells = Columns.OfEach(unit).Sum(each => each.Columns);
            if (column > start)
            {
                var fits = column + gap.Length + cells <= width;
                text.Append(fits ? gap : $"\n{new string(' ', start)}");
                column = fits ? column + gap.Length : start;
            }

            text.Append(unit);
            column += cells;
        }

        return text.ToString();
    }
}
