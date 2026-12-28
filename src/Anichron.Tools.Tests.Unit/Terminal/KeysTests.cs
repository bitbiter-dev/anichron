using Anichron.Testing.Time;
using Anichron.Tools.Terminal;

namespace Anichron.Tools.Tests.Unit.Terminal;

public sealed class KeysTests : IAsyncDisposable
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);

    private readonly Timeline timeline = new();

    public ValueTask DisposeAsync() => timeline.DisposeAsync();

    private static Task<T> BoundedAsync<T>(Task<T> task) => task.WaitAsync(Timeline.DefaultSilenceLimit, TestContext.Current.CancellationToken);

    private static Task<Line?> LineAsync(IKeys keys, string text = "", bool canGoBack = false, string prompt = "")
        => keys.ReadLineAsync(prompt, text, canGoBack, TestContext.Current.CancellationToken);

    [Fact]
    public async Task StreamKeys_ReadKeysAndLinesInTurn_ThenTheEnd()
    {
        var keys = new StreamKeys(new StringReader("ab\r\nline one\nrest"), TextWriter.Null, timeline.Clock);
        var ct = TestContext.Current.CancellationToken;

        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).Should().Be(Keystroke.Of('a'));
        (await BoundedAsync(keys.ReadKeyAsync(Tick, ct))).Should().Be(Keystroke.Of('b'));
        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).IsEnter.Should().BeTrue();
        (await BoundedAsync(LineAsync(keys))).Should().Be(new Line("", false));
        (await BoundedAsync(LineAsync(keys))).Should().Be(new Line("line one", false));
        (await BoundedAsync(LineAsync(keys))).Should().BeNull("a line the input ends in is no answer");
        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).Should().Be(Keystroke.End);
        (await BoundedAsync(keys.ReadKeyAsync(Tick, ct))).Should().Be(Keystroke.End);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StreamKeys_CtrlU_EmptiesTheLine_ItsTextIncluded(bool canGoBack)
        => (await BoundedAsync(LineAsync(new StreamKeys(new StringReader("b\u0015c\n"), TextWriter.Null, timeline.Clock), "a", canGoBack))).Should().Be(new Line("c", false));

    [Fact]
    public async Task StreamKeys_ReadANulCharacterAsAKey()
    {
        var keys = new StreamKeys(new StringReader("\0x"), TextWriter.Null, timeline.Clock);
        var ct = TestContext.Current.CancellationToken;

        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).Should().Be(Keystroke.Of('\0'));
        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).Should().Be(Keystroke.Of('x'));
    }

    [Fact]
    public async Task StreamKeys_WithNoKeyWithinTheTimeout_TimeOut_AndThenReadTheNextKey()
    {
        using var input = new HeldReader();
        var keys = new StreamKeys(input, TextWriter.Null, timeline.Clock);

        var read = keys.ReadKeyAsync(Tick, TestContext.Current.CancellationToken);
        await timeline.ExpectAsync(new TimerArmed(Tick));
        timeline.Clock.Advance(Tick);

        (await BoundedAsync(read)).Should().Be(Keystroke.Timeout);
        input.Write("k");
        (await BoundedAsync(keys.ReadKeyAsync(Tick, TestContext.Current.CancellationToken))).Should().Be(Keystroke.Of('k'));
    }

    [Fact]
    public async Task StreamKeys_Cancelled_Throws()
    {
        using var input = new HeldReader();
        using var stop = new CancellationTokenSource();
        var keys = new StreamKeys(input, TextWriter.Null, timeline.Clock);

        var read = keys.ReadKeyAsync(Tick, stop.Token);
        await timeline.ExpectAsync(new TimerArmed(Tick));
        await stop.CancelAsync();

        Exception? failure = null;
        try
        {
            await BoundedAsync(read);
        }
        catch (OperationCanceledException e)
        {
            failure = e;
        }

        failure.Should().NotBeNull();
    }

    [Fact]
    public async Task TerminalKeys_ReadAKey_CtrlDEndingTheInput()
    {
        var console = new FakeConsole("x\r\u0004");
        var keys = await TerminalKeys.OpenAsync(console, TextWriter.Null, timeline.Clock);
        var ct = TestContext.Current.CancellationToken;

        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).Should().Be(Keystroke.Of('x'));
        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).IsEnter.Should().BeTrue();
        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).Should().Be(Keystroke.End);
    }

    [Fact]
    public async Task StreamKeys_ReadALineInPlaceOfItsText_EscLeavingItOnlyWhereItCan()
    {
        var keys = new StreamKeys(new StringReader("b\u001bc\u001bd\n"), TextWriter.Null, timeline.Clock);

        (await BoundedAsync(LineAsync(keys, "a", canGoBack: true))).Should().Be(new Line("b", true));
        (await BoundedAsync(LineAsync(keys))).Should().Be(new Line("cd", false));
    }

    [Fact]
    public async Task TerminalKeys_ReadALine_ShowingItAsItIsEdited()
    {
        var console = new FakeConsole("") { Width = 10 };
        console.Press("bd", new ConsoleKeyInfo('\0', ConsoleKey.LeftArrow, false, false, false), "c\r");
        await using var output = new StringWriter();
        await output.WriteAsync("Say? ".AsMemory(), TestContext.Current.CancellationToken);

        (await BoundedAsync(LineAsync(await TerminalKeys.OpenAsync(console, output, timeline.Clock), "a", prompt: "Say? "))).Should().Be(new Line("abcd", false));

        output.ToString().Should().Contain("Say? abd", "each key shows at once");
        var screen = new Screen(10);
        screen.Write(output.ToString());
        screen.Rows.Should().Equal("Say? abcd", "");
        screen.Cursor.Should().Be((1, 0), "the next text starts under the line, wherever its cursor was");
    }

    [Fact]
    public async Task TerminalKeys_ALineLeftFromItsFirstRow_LeavesTheNextTextUnderItsLast()
    {
        var console = new FakeConsole("") { Width = 6 };
        console.Press(new ConsoleKeyInfo('\0', ConsoleKey.Home, false, false, false), "\r");
        await using var output = new StringWriter();
        await output.WriteAsync("? ".AsMemory(), TestContext.Current.CancellationToken);

        await BoundedAsync(LineAsync(await TerminalKeys.OpenAsync(console, output, timeline.Clock), "abcdefgh", prompt: "? "));

        var screen = new Screen(6);
        screen.Write(output.ToString());
        screen.Rows.Should().Equal("? abcd", "efgh", "");
        screen.Cursor.Should().Be((2, 0));
    }

    [Fact]
    public async Task TerminalKeys_ALineTallerThanTheTerminal_LeavesNothingAboveItsRows()
    {
        var console = new FakeConsole("abcdefghijklmno\r") { Width = 6, Height = 2 };
        await using var output = new StringWriter();
        await output.WriteAsync("? ".AsMemory(), TestContext.Current.CancellationToken);

        await BoundedAsync(LineAsync(await TerminalKeys.OpenAsync(console, output, timeline.Clock), prompt: "? "));

        var screen = new Screen(6, 2);
        screen.Write(output.ToString());
        screen.Rows.Should().Equal("efghij", "klmno", "");
    }

    /// <summary>Lets time pass without a key: by default as much as an Esc waits for one that belongs to it.</summary>
    /// <param name="milliseconds">How much.</param>
    private async Task NothingFollowsAsync(int milliseconds = 50)
    {
        for (var waited = TimeSpan.Zero; waited < TimeSpan.FromMilliseconds(milliseconds); waited += KeyPresses.Poll)
        {
            await timeline.ExpectAsync(new TimerArmed(KeyPresses.Poll));
            timeline.Clock.Advance(KeyPresses.Poll);
            await timeline.ExpectAsync(new TimerFired(KeyPresses.Poll));
        }
    }

    [Theory]
    [InlineData("x\u001b")]
    [InlineData("x\u001b\u001b")]
    public async Task TerminalKeys_EscAlone_LeavesALine(string typed)
    {
        var line = LineAsync(await TerminalKeys.OpenAsync(new FakeConsole(typed), TextWriter.Null, timeline.Clock), canGoBack: true);
        await NothingFollowsAsync();

        (await BoundedAsync(line)).Should().Be(new Line("x", true));
    }

    [Fact]
    public async Task TerminalKeys_EscAlone_DoesNothingInALineItCantLeave()
    {
        var console = new FakeConsole("x\u001b") { Later = ["y\r"] };
        var line = LineAsync(await TerminalKeys.OpenAsync(console, TextWriter.Null, timeline.Clock));
        await NothingFollowsAsync();

        (await BoundedAsync(line)).Should().Be(new Line("xy", false));
    }

    [Theory]
    [InlineData("a\u001b[1;9Db\r")]
    [InlineData("a\u001b[?1;2$yb\r")]
    [InlineData("a\u001bO5Pb\r")]
    [InlineData("a\u001b\u001b[1;9Db\r")]
    [InlineData("a\u001b[1;9@b\r")]
    [InlineData("a\u001b[1 ~b\r")]
    public async Task TerminalKeys_AnUnknownEscapeSequence_ChangesNothing(string typed)
        => (await BoundedAsync(LineAsync(await TerminalKeys.OpenAsync(new FakeConsole(typed), TextWriter.Null, timeline.Clock), canGoBack: true)))
            .Should().Be(new Line("ab", false));

    [Theory]
    [InlineData("a\u001b", "[1;9Db\r")]
    [InlineData("a\u001b[1;", "9Db\r")]
    public async Task TerminalKeys_AnUnknownEscapeSequenceInTwoReads_ChangesNothing(string first, string rest)
    {
        var console = new FakeConsole(first);
        var line = LineAsync(await TerminalKeys.OpenAsync(console, TextWriter.Null, timeline.Clock), canGoBack: true);
        await timeline.ExpectAsync(new TimerArmed(KeyPresses.Poll));
        console.Press(rest);
        timeline.Clock.Advance(KeyPresses.Poll);

        (await BoundedAsync(line)).Should().Be(new Line("ab", false));
    }

    [Fact]
    public async Task TerminalKeys_ASequenceTheConsoleReadsAsAltAndItsFirstCharacter_ChangesNothing()
    {
        var console = new FakeConsole("a");
        console.Press("\u001bO");
        console.Press("1\u001bO");
        console.Press("1;9Db\r");

        (await BoundedAsync(LineAsync(await TerminalKeys.OpenAsync(console, TextWriter.Null, timeline.Clock)))).Should().Be(new Line("ab", false));
    }

    [Theory]
    [InlineData("a\u001b[1", 1000)]
    [InlineData("a\u001bO", 50)]
    public async Task TerminalKeys_AfterASequenceThatNeverEnds_TheNextKeyIsTyped(string typed, int milliseconds)
    {
        var console = new FakeConsole(typed) { Later = ["b\r"] };
        var line = LineAsync(await TerminalKeys.OpenAsync(console, TextWriter.Null, timeline.Clock), canGoBack: true);
        await NothingFollowsAsync(milliseconds);

        (await BoundedAsync(line)).Should().Be(new Line("ab", false));
    }

    [Theory]
    [InlineData("a[b")]
    [InlineData("a[[2b")]
    [InlineData("a[200b")]
    [InlineData("[201~")]
    public async Task TerminalKeys_ABracket_IsTyped_WhateverComesBehindIt(string typed)
        => (await BoundedAsync(LineAsync(await TerminalKeys.OpenAsync(new FakeConsole($"{typed}\r"), TextWriter.Null, timeline.Clock))))
            .Should().Be(new Line(typed, false));

    [Fact]
    public async Task TerminalKeys_AKeyReadTogetherWithABracket_IsThereWithoutAWait()
    {
        var keys = await TerminalKeys.OpenAsync(new FakeConsole("[b"), TextWriter.Null, timeline.Clock);
        var ct = TestContext.Current.CancellationToken;

        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).Should().Be(Keystroke.Of('['));
        (await BoundedAsync(keys.ReadKeyAsync(TimeSpan.Zero, ct))).Should().Be(Keystroke.Of('b'));
    }

    [Fact]
    public async Task TerminalKeys_ABracketNothingFollows_IsTyped()
    {
        var console = new FakeConsole("a[") { Later = ["b\r"] };
        var line = LineAsync(await TerminalKeys.OpenAsync(console, TextWriter.Null, timeline.Clock));
        await NothingFollowsAsync(1000);

        (await BoundedAsync(line)).Should().Be(new Line("a[b", false));
    }

    [Theory]
    [InlineData("a\u001b[1\r")]
    [InlineData("a\u001b[1\u001b[2D\r")]
    [InlineData("a\u001b[1\u007f\r")]
    public async Task TerminalKeys_AControlKeyCutsASequenceShort_AndCounts(string typed)
        => (await BoundedAsync(LineAsync(await TerminalKeys.OpenAsync(new FakeConsole(typed), TextWriter.Null, timeline.Clock))))
            .Should().Be(new Line("a", false));

    [Fact]
    public async Task TerminalKeys_APaste_GoesIntoTheLineWithItsLineBreaks_AndOnlyATypedEnterEndsIt()
    {
        var console = new FakeConsole("a\u001b[200~one\r\rtwo\u001b[1;9D\u0004\n\u001b[201~!\rs");
        var keys = await TerminalKeys.OpenAsync(console, TextWriter.Null, timeline.Clock);

        (await BoundedAsync(LineAsync(keys, canGoBack: true))).Should().Be(new Line("aone\n\ntwo\n!", false));
        (await BoundedAsync(keys.ReadKeyAsync(null, TestContext.Current.CancellationToken))).Should().Be(Keystroke.Of('s'));
    }

    [Theory]
    [InlineData("\u001b", "[201~")]
    [InlineData("\u001b[", "201~")]
    [InlineData("\u001b[20", "1~")]
    public async Task TerminalKeys_APasteWhoseEndComesInTwoParts_WaitsForTheRest_HoweverLate(string first, string rest)
    {
        var console = new FakeConsole($"\u001b[200~one{first}") { Later = [rest, "!\r"] };

        (await BoundedAsync(LineAsync(await TerminalKeys.OpenAsync(console, TextWriter.Null, timeline.Clock)))).Should().Be(new Line("one!", false));
    }

    [Theory]
    [InlineData("a[201~y\rb", "a[201~y\nb!")]
    [InlineData("a[201~", "a[201~!")]
    public async Task TerminalKeys_AMarkerInThePastedText_IsText(string pasted, string expected)
        => (await BoundedAsync(LineAsync(await TerminalKeys.OpenAsync(new FakeConsole($"\u001b[200~{pasted}\u001b[201~!\r"), TextWriter.Null, timeline.Clock))))
            .Should().Be(new Line(expected, false));

    [Theory]
    [InlineData("\u001b[", "200~y\r\u001b[201~s")]
    [InlineData("\u001b[20", "0~y\r\u001b[201~s")]
    public async Task TerminalKeys_APasteWhoseStartComesInTwoParts_IsNoKey(string first, string rest)
    {
        var console = new FakeConsole(first);
        var read = (await TerminalKeys.OpenAsync(console, TextWriter.Null, timeline.Clock)).ReadKeyAsync(null, TestContext.Current.CancellationToken);
        await NothingFollowsAsync(990);
        await timeline.ExpectAsync(new TimerArmed(KeyPresses.Poll));
        console.Press(rest);
        timeline.Clock.Advance(KeyPresses.Poll);

        (await BoundedAsync(read)).Should().Be(Keystroke.Of('s'));
    }

    [Theory]
    [InlineData("\u001b[200~n\ry\r\u001b[201~s")]
    [InlineData("\u001b[110us")]
    public async Task TerminalKeys_APasteOrAnUnknownSequence_IsNoKey(string typed)
        => (await BoundedAsync((await TerminalKeys.OpenAsync(new FakeConsole(typed), TextWriter.Null, timeline.Clock))
                .ReadKeyAsync(Tick, TestContext.Current.CancellationToken)))
            .Should().Be(Keystroke.Of('s'));

    [Fact]
    public async Task TerminalKeys_HaveTheTerminalMarkPastes_UntilDisposed_ButNotForAProgramItIsLentTo()
    {
        await using var output = new StringWriter();
        await using (var keys = await TerminalKeys.OpenAsync(new FakeConsole("x"), output, timeline.Clock))
        {
            await BoundedAsync(keys.ReadKeyAsync(null, TestContext.Current.CancellationToken));
            await output.WriteAsync("asked,".AsMemory(), TestContext.Current.CancellationToken);
            (await keys.LendAsync(async () =>
            {
                await output.WriteAsync("lent".AsMemory(), TestContext.Current.CancellationToken);
                return 7;
            })).Should().Be(7);
            await output.WriteAsync(",back".AsMemory(), TestContext.Current.CancellationToken);
        }

        output.ToString().Should().Be("\u001b[?2004hasked,\u001b[?2004llent\u001b[?2004h,back\u001b[?2004l");
    }

    [Fact]
    public async Task TerminalKeys_MarkPastesAgain_AfterAProgramFailed()
    {
        await using var output = new StringWriter();
        var keys = await TerminalKeys.OpenAsync(new FakeConsole(""), output, timeline.Clock);

        await FluentActions.Awaiting(() => keys.LendAsync(() => Task.FromException<int>(new IOException()))).Should().ThrowAsync<IOException>();

        output.ToString().Should().EndWith("\u001b[?2004l\u001b[?2004h");
    }

    [Fact]
    public async Task TerminalKeys_ResumedAfterCtrlZ_MarkPastesAgain_ButNotForAProgramTheyAreLentTo()
    {
        var console = new FakeConsole("");
        await using var output = new StringWriter();
        await using (var keys = await TerminalKeys.OpenAsync(console, output, timeline.Clock))
        {
            console.Resume();
            await output.WriteAsync(",".AsMemory(), TestContext.Current.CancellationToken);
            await keys.LendAsync(() =>
            {
                console.Resume();
                return Task.FromResult(0);
            });
            await output.WriteAsync(",".AsMemory(), TestContext.Current.CancellationToken);
            console.Resume();
        }

        console.Resume();
        output.ToString().Should().Be(
            "\u001b[?2004h\u001b[?2004h,\u001b[?2004l\u001b[?2004l\u001b[?2004h,\u001b[?2004h\u001b[?2004l");
    }

    [Fact]
    public async Task StreamKeys_AreLentAsTheyAre()
        => (await new StreamKeys(TextReader.Null, TextWriter.Null, timeline.Clock).LendAsync(() => Task.FromResult(7))).Should().Be(7);

    [Fact]
    public async Task TerminalKeys_AMarkedPasteThatWaited_IsNoKeyEither()
    {
        var console = new FakeConsole("r");
        var keys = await TerminalKeys.OpenAsync(console, TextWriter.Null, timeline.Clock);
        await BoundedAsync(keys.ReadKeyAsync(null, TestContext.Current.CancellationToken));
        console.Press("\u001b[200~torn\r\rskips\u001b[201~n");

        (await BoundedAsync(keys.ReadKeyAsync(null, TestContext.Current.CancellationToken))).Should().Be(Keystroke.Of('n'));
    }

    [Fact]
    public async Task TerminalKeys_AnEscWithAKeyRightBehindIt_IsThatKeyWithAlt()
        => (await BoundedAsync(LineAsync(await TerminalKeys.OpenAsync(new FakeConsole("one two\u001bb\u001bbx\r"), TextWriter.Null, timeline.Clock), canGoBack: true)))
            .Should().Be(new Line("xone two", false));

    [Fact]
    public async Task TerminalKeys_AnEscRightBeforeAnArrow_MovesByWord()
    {
        var console = new FakeConsole("one two\u001b");
        console.Press(new ConsoleKeyInfo('\0', ConsoleKey.LeftArrow, false, false, false), "x\r");

        (await BoundedAsync(LineAsync(await TerminalKeys.OpenAsync(console, TextWriter.Null, timeline.Clock), canGoBack: true)))
            .Should().Be(new Line("one xtwo", false));
    }

    [Fact]
    public async Task TerminalKeys_CtrlDInALine_EndsTheInput()
        => (await BoundedAsync(LineAsync(await TerminalKeys.OpenAsync(new FakeConsole("x\u0004"), TextWriter.Null, timeline.Clock)))).Should().BeNull();

    [Fact]
    public async Task TerminalKeys_WaitForAKeyUntilTheTimeout()
    {
        var console = new FakeConsole("");
        var keys = await TerminalKeys.OpenAsync(console, TextWriter.Null, timeline.Clock);

        var read = keys.ReadKeyAsync(Tick, TestContext.Current.CancellationToken);
        await timeline.ExpectAsync(new TimerArmed(KeyPresses.Poll));
        timeline.Clock.Advance(KeyPresses.Poll);
        await timeline.ExpectAsync(new TimerFired(KeyPresses.Poll), new TimerArmed(KeyPresses.Poll));
        console.Press("y");
        timeline.Clock.Advance(KeyPresses.Poll);

        (await BoundedAsync(read)).Should().Be(Keystroke.Of('y'));

        var late = keys.ReadKeyAsync(Tick, TestContext.Current.CancellationToken);
        await timeline.ExpectAsync(new TimerFired(KeyPresses.Poll), new TimerArmed(KeyPresses.Poll));
        timeline.Clock.Advance(Tick - KeyPresses.Poll);
        await timeline.ExpectAsync(new TimerFired(KeyPresses.Poll), new TimerArmed(KeyPresses.Poll));
        timeline.Clock.Advance(KeyPresses.Poll);

        (await BoundedAsync(late)).Should().Be(Keystroke.Timeout);
    }

    private sealed class FakeConsole : IConsole, IDisposable
    {
        private readonly Queue<ConsoleKeyInfo> waiting = new();
        private Action onResume = () => { };
        private int laterRead;

        public FakeConsole(string keys) => Press(keys);

        public bool IsInputRedirected => false;

        public bool IsOutputRedirected => false;

        public TextReader In => TextReader.Null;

        public bool KeyAvailable => waiting.Count > 0;

        public int Width { get; init; } = 80;

        public int Height { get; init; } = 24;

        /// <summary>What comes only once a read blocks for it, a read at a time.</summary>
        public IReadOnlyList<string> Later { get; init; } = [];

        public ConsoleKeyInfo ReadKey()
        {
            if (waiting.Count == 0)
                Press(Later[laterRead++]);
            return waiting.Dequeue();
        }

        public IDisposable OnResume(Action resumed)
        {
            onResume = resumed;
            return this;
        }

        /// <summary>Goes on after Ctrl-Z, as <c>fg</c> makes it.</summary>
        public void Resume() => onResume();

        /// <summary>Ends what <see cref="OnResume"/> started.</summary>
        public void Dispose() => onResume = () => { };

        public void Press(params object[] keys)
        {
            foreach (var key in keys.SelectMany(key => key is string typed ? Read(typed) : [(ConsoleKeyInfo)key]))
                waiting.Enqueue(key);
        }

        /// <summary>The keys .NET makes of one read: an Esc and one character at its end are that character, with Alt only when it is a letter.</summary>
        /// <param name="typed">What the read got.</param>
        private static IEnumerable<ConsoleKeyInfo> Read(string typed)
            => typed is [.. var before, '\u001b', not '\u001b' and var last]
                ? before.Select(Typed).Append(new ConsoleKeyInfo(last, default, false, char.IsAsciiLetter(last), false))
                : typed.Select(Typed);

        private static ConsoleKeyInfo Typed(char key) => new(key, default, false, false, false);
    }

    [Theory]
    [InlineData("\n", "iOS 26.1", false)]
    [InlineData("\u001b", "iOS 26.1", true)]
    [InlineData("iOS 26.2\n", "iOS 26.2", false)]
    [InlineData("\u0015\n", "", false)]
    public async Task StreamKeys_OfferALinesText_KeptWhenNothingIsTyped(string typed, string text, bool wentBack)
    {
        var output = new StringWriter();

        (await BoundedAsync(LineAsync(new StreamKeys(new StringReader(typed), output, timeline.Clock), "iOS 26.1", canGoBack: true)))
            .Should().Be(new Line(text, wentBack));

        output.ToString().Should().Be("[iOS 26.1] ");
    }

    [Fact]
    public async Task StreamKeys_ShowNothing_ForALineWithoutAText()
    {
        var output = new StringWriter();

        await BoundedAsync(LineAsync(new StreamKeys(new StringReader("a\n"), output, timeline.Clock)));

        output.ToString().Should().BeEmpty();
    }
}
