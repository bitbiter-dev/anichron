using System.Globalization;
using System.Text;

namespace Anichron.Tools.Terminal;

/// <summary>A line being typed at a terminal after its prompt: its text, its cursor, and how both are drawn.</summary>
/// <param name="prompt">What the line starts with, already on the screen with the cursor after it.</param>
/// <param name="text">The text it starts with.</param>
internal sealed class LineEditor(string prompt, string text)
{
    /// <summary>Moves on to the next row when the one before is full, where a terminal waits for one more character.</summary>
    private const string leaveFullRow = " \r";

    /// <summary>Clears from a row's start on, after a blank: tmux keeps a screen cleared from its first cell in its history.</summary>
    private const string clearFromRowStart = "\r \u001b[J\r";
    private const char lineBreakSign = '⏎';
    private const char ctrlA = '\u0001';
    private const char ctrlE = '\u0005';
    private const char ctrlK = '\u000b';
    private const char ctrlU = '\u0015';
    private const char ctrlW = '\u0017';

    private int cursor = text.Length;
    private int? drawnRow;

    public string Text { get; private set; } = text;

    private int Previous => Starts.LastOrDefault(start => start < cursor);

    private int Next => Starts.FirstOrDefault(start => start > cursor, Text.Length);

    private string Shown => Text.Replace('\n', lineBreakSign);

    private int[] Starts => StringInfo.ParseCombiningCharacters(Text);

    /// <summary>What each editing key does, by word or not.</summary>
    private Dictionary<ConsoleKey, Action<bool>> Edits => new()
    {
        [ConsoleKey.LeftArrow] = byWord => cursor = byWord ? WordStart : Previous,
        [ConsoleKey.RightArrow] = byWord => cursor = byWord ? WordEnd : Next,
        [ConsoleKey.Home] = _ => cursor = 0,
        [ConsoleKey.End] = _ => cursor = Text.Length,
        [ConsoleKey.Backspace] = byWord => Delete(byWord ? WordStart : Previous, cursor),
        [ConsoleKey.Delete] = byWord => Delete(cursor, byWord ? WordEnd : Next),
    };

    private int WordStart
        => Starts.Where(start => start < cursor).Reverse().SkipWhile(start => !IsInWord(start)).TakeWhile(IsInWord).LastOrDefault();

    private int WordEnd
        => Starts.Where(start => start >= cursor).SkipWhile(start => !IsInWord(start)).SkipWhile(IsInWord).FirstOrDefault(Text.Length);

    /// <summary>Types, moves or deletes; a key that does none of them changes nothing.</summary>
    /// <param name="key">The key.</param>
    public void Press(ConsoleKeyInfo key)
    {
        if (Edits.TryGetValue(key.Key, out var edit))
            edit((key.Modifiers & (ConsoleModifiers.Alt | ConsoleModifiers.Control)) != 0);
        else
            PressCharacter(key.KeyChar, key.Modifiers.HasFlag(ConsoleModifiers.Alt));
    }

    /// <summary>Puts a pasted text in, its line breaks as <c>\n</c> and its other control characters left out.</summary>
    /// <param name="pasted">The text.</param>
    public void Paste(string pasted)
        => Insert(string.Concat(pasted.ReplaceLineEndings("\n").Replace('\t', ' ').Where(c => c == '\n' || !char.IsControl(c))));

    /// <summary>Puts the cursor after the text, to leave the line.</summary>
    public void MoveToEnd() => cursor = Text.Length;

    /// <summary>What draws the line over how it was last drawn: of a line taller than the terminal, only the rows up to the cursor's that fit.</summary>
    /// <param name="width">The terminal's width, in columns.</param>
    /// <param name="height">Its height, in rows; 0 when it gives none.</param>
    public string Draw(int width, int height)
    {
        var line = prompt + Shown;
        var (row, column) = After(prompt + Shown[..cursor], width);
        var rows = Wrapped(line, width).RowStarts;
        var fitting = Math.Max(1, height);
        var first = Math.Max(0, row - fitting + 1);
        var end = Math.Min(first + fitting, rows.Count);
        var drawing = new StringBuilder(leaveFullRow).Append(Up(drawnRow ?? After(prompt, width).Row)).Append(clearFromRowStart);
        drawing.Append(end < rows.Count ? line[rows[first]..rows[end]] : line[rows[first]..] + leaveFullRow);
        drawing.Append(Up(end - 1 - row)).Append(CultureInfo.InvariantCulture, $"\u001b[{column + 1}G");
        drawnRow = row - first;
        return drawing.ToString();
    }

    private void PressCharacter(char character, bool alt)
    {
        switch (character)
        {
            case 'b' when alt:
                cursor = WordStart;
                break;
            case 'f' when alt:
                cursor = WordEnd;
                break;
            case 'd' when alt:
                Delete(cursor, WordEnd);
                break;
            case ctrlA:
                cursor = 0;
                break;
            case ctrlE:
                cursor = Text.Length;
                break;
            case ctrlK:
                Delete(cursor, Text.Length);
                break;
            case ctrlU:
                Delete(0, cursor);
                break;
            case ctrlW:
                Delete(WordStart, cursor);
                break;
            case '\t':
                PressCharacter(' ', alt);
                break;
            default:
                if (!alt && !char.IsControl(character))
                    Insert(character.ToString());
                break;
        }
    }

    private bool IsInWord(int start) => Rune.TryGetRuneAt(Text, start, out var first) && Rune.IsLetterOrDigit(first);

    private void Insert(string typed)
    {
        Text = Text.Insert(cursor, typed);
        cursor += typed.Length;
    }

    private void Delete(int from, int to)
    {
        Text = Text.Remove(from, to - from);
        cursor = from;
    }

    private static string Up(int rows) => rows > 0 ? $"\u001b[{rows}A" : "";

    /// <summary>Where the cursor stands after <paramref name="shown"/>, drawn from a row's start.</summary>
    /// <param name="shown">What is drawn.</param>
    /// <param name="width">The terminal's width, in columns.</param>
    private static (int Row, int Column) After(string shown, int width)
    {
        var (rowStarts, column) = Wrapped(shown, width);
        return (rowStarts.Count - 1, column);
    }

    /// <summary>Where each row of <paramref name="shown"/> starts in it, and the column after it; after a full last row comes an empty one.</summary>
    /// <param name="shown">What is drawn.</param>
    /// <param name="width">The terminal's width, in columns.</param>
    private static (List<int> RowStarts, int Column) Wrapped(string shown, int width)
    {
        List<int> rowStarts = [0];
        var (at, column) = (0, 0);
        foreach (var (text, cells) in Columns.OfEach(shown))
        {
            if (column + cells > width)
                StartRow();
            column += cells;
            at += text.Length;
        }

        if (column >= width)
            StartRow();
        return (rowStarts, column);

        void StartRow()
        {
            rowStarts.Add(at);
            column = 0;
        }
    }
}
