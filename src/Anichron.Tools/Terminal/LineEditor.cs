using System.Globalization;
using System.Text;

namespace Anichron.Tools.Terminal;

/// <summary>A line being typed at a terminal after its prompt: its text, its cursor, and how both are drawn.</summary>
/// <param name="prompt">What the line starts with, already on the screen with the cursor after it.</param>
/// <param name="text">The text it starts with.</param>
internal sealed class LineEditor(string prompt, string text)
{
    private const char firstWide = '\u2e80';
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
    {
        get
        {
            var at = cursor;
            while (at > 0 && !IsInWord(Text[at - 1]))
                at--;
            while (at > 0 && IsInWord(Text[at - 1]))
                at--;
            return at;
        }
    }

    private int WordEnd
    {
        get
        {
            var at = cursor;
            while (at < Text.Length && !IsInWord(Text[at]))
                at++;
            while (at < Text.Length && IsInWord(Text[at]))
                at++;
            return at;
        }
    }

    /// <summary>Types, moves or deletes; a key that does none of them changes nothing.</summary>
    /// <param name="key">The key.</param>
    public void Press(ConsoleKeyInfo key)
    {
        if (Edits.TryGetValue(key.Key, out var edit))
            edit((key.Modifiers & (ConsoleModifiers.Alt | ConsoleModifiers.Control)) != 0);
        else
            PressCharacter(key.KeyChar, key.Modifiers.HasFlag(ConsoleModifiers.Alt));
    }

    /// <summary>Puts the cursor after the text, to leave the line.</summary>
    public void MoveToEnd() => cursor = Text.Length;

    /// <summary>What draws the line over how it was last drawn.</summary>
    /// <param name="width">The terminal's width, in columns.</param>
    public string Draw(int width)
    {
        var (row, column) = After(prompt + Text[..cursor], width);
        var (lastRow, lastColumn) = After(prompt + Text, width);
        var drawing = new StringBuilder();
        if (drawnRow is null && After(prompt, width) is { Row: > 0, Column: 0 })
            drawing.Append(" \r");
        drawing.Append(Up(drawnRow ?? After(prompt, width).Row)).Append("\r\u001b[J").Append(prompt).Append(Text);
        if (lastRow > 0 && lastColumn == 0)
            drawing.Append(" \r");
        drawing.Append(Up(lastRow - row)).Append(CultureInfo.InvariantCulture, $"\u001b[{column + 1}G");
        drawnRow = row;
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
                    Text = Text.Insert(cursor++, character.ToString());
                break;
        }
    }

    private static bool IsInWord(char character)
        => char.IsLetterOrDigit(character) || char.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark;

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
        var (row, column) = (0, 0);
        var elements = StringInfo.GetTextElementEnumerator(shown);
        while (elements.MoveNext())
        {
            var cells = elements.GetTextElement()[0] >= firstWide ? 2 : 1;
            if (column + cells > width)
                (row, column) = (row + 1, 0);
            column += cells;
        }

        return column >= width ? (row + 1, 0) : (row, column);
    }
}
