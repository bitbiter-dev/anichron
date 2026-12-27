using Anichron.Tools.Terminal;

namespace Anichron.Tools.Tests.Unit.Terminal;

public sealed class LineEditorTests
{
    private static ConsoleKeyInfo Key(ConsoleKey key, char character = '\0', bool alt = false, bool control = false) => new(character, key, false, alt, control);

    private static ConsoleKeyInfo Typed(char character) => Key(default, character);

    /// <summary>The key a name stands for: its modifiers, then a <see cref="ConsoleKey"/> or a character.</summary>
    /// <param name="name">Its name, such as <c>Alt+b</c>.</param>
    private static ConsoleKeyInfo Named(string name)
    {
        var parts = name.Split('+');
        var alt = parts.Contains("Alt");
        var control = parts.Contains("Ctrl");
        if (parts[^1].Length > 1)
            return Key(Enum.Parse<ConsoleKey>(parts[^1]), alt: alt, control: control);
        return Key(default, control ? (char)(parts[^1][0] - 'A' + 1) : parts[^1][0], alt, control);
    }

    /// <summary>The line's text once <paramref name="keys"/> are pressed, <c>|</c> typed where the cursor is.</summary>
    /// <param name="text">The text it starts with.</param>
    /// <param name="keys">Their names, blanks between them.</param>
    private static string Pressed(string text, string keys)
    {
        var line = new LineEditor("", text);
        foreach (var name in keys.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            line.Press(Named(name));
        line.Press(Typed('|'));
        return line.Text;
    }

    [Theory]
    [InlineData("one two", "", "one two|")]
    [InlineData("one two", "LeftArrow", "one tw|o")]
    [InlineData("one two", "LeftArrow LeftArrow RightArrow", "one tw|o")]
    [InlineData("one two", "RightArrow", "one two|")]
    [InlineData("one two", "Home", "|one two")]
    [InlineData("one two", "Home LeftArrow", "|one two")]
    [InlineData("one two", "Home RightArrow RightArrow", "on|e two")]
    [InlineData("one two", "Home End", "one two|")]
    [InlineData("one two", "Ctrl+A", "|one two")]
    [InlineData("one two", "Ctrl+A Ctrl+E", "one two|")]
    [InlineData("one two", "x", "one twox|")]
    [InlineData("one two", "Home x y", "xy|one two")]
    public void AKeyMovesTheCursor_AndTextGoesInWhereItIs(string text, string keys, string expected)
        => Pressed(text, keys).Should().Be(expected);

    [Theory]
    [InlineData("one, two3 ", "Alt+LeftArrow", "one, |two3 ")]
    [InlineData("one, two3 ", "Ctrl+LeftArrow Ctrl+LeftArrow", "|one, two3 ")]
    [InlineData("one, two3 ", "Alt+b Alt+b Alt+b", "|one, two3 ")]
    [InlineData(" one", "Alt+b Alt+b", "| one")]
    [InlineData("one, two3 ", "Home Alt+RightArrow", "one|, two3 ")]
    [InlineData("one, two3 ", "Home Ctrl+RightArrow Ctrl+RightArrow", "one, two3| ")]
    [InlineData("one, two3 ", "Home Alt+f Alt+f Alt+f", "one, two3 |")]
    [InlineData("one two", "Home Alt+f Alt+f", "one two|")]
    public void AltOrCtrlMovesByWord(string text, string keys, string expected)
        => Pressed(text, keys).Should().Be(expected);

    [Theory]
    [InlineData("one two", "Backspace", "one tw|")]
    [InlineData("one two", "Home Backspace", "|one two")]
    [InlineData("one two", "LeftArrow LeftArrow Backspace", "one |wo")]
    [InlineData("one two", "Home Delete", "|ne two")]
    [InlineData("one two", "Delete", "one two|")]
    [InlineData("one two", "Alt+Backspace", "one |")]
    [InlineData("one two", "LeftArrow Ctrl+W", "one |o")]
    [InlineData("one two", "Home Alt+Delete", "| two")]
    [InlineData("one two", "Home Alt+d", "| two")]
    [InlineData("one two", "LeftArrow LeftArrow Ctrl+U", "|wo")]
    [InlineData("one two", "LeftArrow LeftArrow Ctrl+K", "one t|")]
    public void AKeyDeletesACharacter_AWord_OrAllToAnEnd(string text, string keys, string expected)
        => Pressed(text, keys).Should().Be(expected);

    [Theory]
    [InlineData("Alt+x")]
    [InlineData("UpArrow")]
    [InlineData("Ctrl+B")]
    [InlineData("Ctrl+D")]
    [InlineData("Ctrl+F")]
    public void AnyOtherKeyChangesNothing(string key) => Pressed("ab", $"LeftArrow {key}").Should().Be("a|b");

    [Fact]
    public void AWithoutAlt_B_D_AndF_AreTyped() => Pressed("", "b d f").Should().Be("bdf|");

    [Theory]
    [InlineData("ae\u0301b", "LeftArrow LeftArrow", "a|e\u0301b")]
    [InlineData("cafe\u0301s x", "Home Alt+RightArrow", "cafe\u0301s| x")]
    [InlineData("x cafe\u0301s", "Alt+LeftArrow", "x |cafe\u0301s")]
    [InlineData("a😀b", "LeftArrow Backspace", "a|b")]
    [InlineData("x \u0915\u093fa", "Alt+LeftArrow", "x |\u0915\u093fa")]
    [InlineData("\u0915\u093f x", "Home Alt+RightArrow", "\u0915\u093f| x")]
    [InlineData("\u0915\u093f x", "Home Alt+Delete", "| x")]
    [InlineData("x \u0645\u06cc\u200c\u062e", "Ctrl+W", "x |")]
    [InlineData("\u0645\u06cc\u200c\u062e x", "Home Alt+f", "\u0645\u06cc\u200c\u062e| x")]
    [InlineData("a 𝒜b", "Alt+b", "a |𝒜b")]
    [InlineData("a 👍🏽", "Alt+b", "|a 👍🏽")]
    [InlineData("a😀b", "Home RightArrow RightArrow", "a😀|b")]
    public void ACharacterOfSeveralCodeUnitsIsOne(string text, string keys, string expected)
        => Pressed(text, keys).Should().Be(expected);

    [Fact]
    public void ATabIsTypedAsASpace() => Pressed("ab", "LeftArrow Ctrl+I").Should().Be("a |b");

    [Fact]
    public void APaste_GoesInWhereTheCursorIs_ItsLineBreaksKept_WithoutControls()
    {
        var line = new LineEditor("", "ad");
        line.Press(Named("LeftArrow"));

        line.Paste("b\r\n\r\tc\u0001\0\n");

        line.Text.Should().Be("ab\n\n c\nd");
        line.Press(Typed('|'));
        line.Text.Should().Be("ab\n\n c\n|d");
    }

    [Fact]
    public void ALineBreak_IsDrawnAsASign()
        => Drawn("? ", new LineEditor("? ", "a\nbc")).Rows.Should().Equal("above", "? a⏎bc", "");

    private static Screen Drawn(string prompt, LineEditor line, params ConsoleKeyInfo[] keys) => DrawnWithin(24, prompt, line, keys);

    private static Screen DrawnWithin(int height, string prompt, LineEditor line, params ConsoleKeyInfo[] keys)
    {
        var screen = new Screen(6, height);
        screen.Write("above\n" + prompt);
        screen.Write(line.Draw(6, height));
        foreach (var key in keys)
        {
            line.Press(key);
            screen.Write(line.Draw(6, height));
        }

        return screen;
    }

    [Theory]
    [InlineData("? ", "", 0, "?", 1, 2)]
    [InlineData("? ", "abc", 0, "? abc", 1, 5)]
    [InlineData("? ", "abc", 2, "? abc", 1, 3)]
    [InlineData("? ", "abcd", 0, "? abcd|", 2, 0)]
    [InlineData("? ", "abcd", 1, "? abcd|", 1, 5)]
    [InlineData("? ", "abcdefghijk", 0, "? abcd|efghij|k", 3, 1)]
    [InlineData("? ", "abcdefghijk", 7, "? abcd|efghij|k", 2, 0)]
    [InlineData("? ", "abcdefghijk", 9, "? abcd|efghij|k", 1, 4)]
    [InlineData("? ", "abc写d", 0, "? abc|写d", 2, 3)]
    [InlineData("? ", "ab写d", 1, "? ab写|d", 2, 0)]
    [InlineData("? ", "ab⺀d", 0, "? ab⺀|d", 2, 1)]
    [InlineData("? ", "ab✅d", 0, "? ab✅|d", 2, 1)]
    [InlineData("? ", "abc✅", 1, "? abc|✅", 1, 5)]
    [InlineData("? ", "ｱｶab", 0, "? ｱｶab|", 2, 0)]
    [InlineData("\u001b[31m?\u001b[0m ", "abc", 0, "? abc", 1, 5)]
    [InlineData("? ", "e\u0301ab", 0, "? e\u0301ab", 1, 5)]
    [InlineData("what? ", "", 0, "what?|", 2, 0)]
    [InlineData("what? ", "ab", 1, "what?|ab", 2, 1)]
    [InlineData("so what? ", "", 0, "so wha|t?", 2, 3)]
    [InlineData("so what? ", "ab", 0, "so wha|t? ab", 2, 5)]
    public void ALineIsDrawnUnderWhatIsAbove_WrappedAtTheWidth(string prompt, string text, int left, string rows, int row, int column)
    {
        var screen = Drawn(prompt, new LineEditor(prompt, text), [.. Enumerable.Repeat(Key(ConsoleKey.LeftArrow), left)]);

        screen.Rows.Should().Equal($"above|{rows}".Split('|').AsEnumerable());
        screen.Cursor.Should().Be((row, column));
    }

    [Theory]
    [InlineData("? ", "abcdefghijklmnopqrstuvwx", 0, "klmnop|qrstuv|wx", 3, 2)]
    [InlineData("? ", "abcdefghijklmnopqrstuvwx", 3, "efghij|klmnop|qrstuv", 3, 5)]
    [InlineData("? ", "abcdefghijklmnopqrstuvwx", 14, "? abcd|efghij|klmnop", 3, 0)]
    [InlineData("? ", "abcdefghijklmnopqrstuvwx", 24, "? abcd|efghij|klmnop", 1, 2)]
    [InlineData("? ", "abcdefghijklmnop", 0, "efghij|klmnop|", 3, 0)]
    [InlineData("? ", "abcdefghij", 0, "? abcd|efghij|", 3, 0)]
    [InlineData("\u001b[31m?\u001b[0m ", "abcdefghijklmnopqrst", 5, "? abcd|efghij|klmnop", 3, 5)]
    [InlineData("\u001b[31m?\u001b[0m ", "abcdefghijklmnopqrst", 0, "efghij|klmnop|qrst", 3, 4)]
    public void OfALineTallerThanTheScreen_OnlyTheRowsUpToTheCursorsAreDrawn(string prompt, string text, int left, string rows, int row, int column)
    {
        var screen = DrawnWithin(3, prompt, new LineEditor(prompt, text), [.. Enumerable.Repeat(Key(ConsoleKey.LeftArrow), left)]);

        screen.Rows.Should().Equal($"above|{rows}".Split('|').AsEnumerable(), "nothing is left above the screen");
        screen.Cursor.Should().Be((row, column));
    }

    [Fact]
    public void OnATerminalThatGivesNoHeight_TheCursorsRowIsDrawn()
    {
        var screen = new Screen(6);
        screen.Write("? ");

        screen.Write(new LineEditor("? ", "abcdef").Draw(6, 0));

        screen.Rows.Should().Equal("ef");
    }

    [Fact]
    public void AShorterLineLeavesNothingOfTheLongerOne()
    {
        var screen = Drawn("? ", new LineEditor("? ", "abcdefghijk"), Key(ConsoleKey.LeftArrow), Key(default, '\u0015'));

        screen.Rows.Should().Equal("above", "? k");
        screen.Cursor.Should().Be((1, 2));
    }

    [Fact]
    public void ALineLeftFromItsMiddle_IsDrawnWithTheCursorAfterIt()
    {
        var line = new LineEditor("? ", "abcdefgh");
        var screen = Drawn("? ", line, Key(ConsoleKey.Home));
        screen.Cursor.Should().Be((1, 2));

        line.MoveToEnd();
        screen.Write(line.Draw(6, 24));

        screen.Cursor.Should().Be((2, 4));
    }
}
