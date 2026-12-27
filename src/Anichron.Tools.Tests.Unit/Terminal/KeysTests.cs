using Anichron.Testing.Time;
using Anichron.Tools.Terminal;
using System.Collections.Concurrent;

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
        var keys = new StreamKeys(new StringReader("ab\r\nline one\nrest"), timeline.Clock);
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

    [Fact]
    public async Task StreamKeys_ReadANulCharacterAsAKey()
    {
        var keys = new StreamKeys(new StringReader("\0x"), timeline.Clock);
        var ct = TestContext.Current.CancellationToken;

        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).Should().Be(Keystroke.Of('\0'));
        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).Should().Be(Keystroke.Of('x'));
    }

    [Fact]
    public async Task StreamKeys_WithNoKeyWithinTheTimeout_TimeOut_AndThenReadTheNextKey()
    {
        using var input = new HeldReader();
        var keys = new StreamKeys(input, timeline.Clock);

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
        var keys = new StreamKeys(input, timeline.Clock);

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
        var keys = new TerminalKeys(console, TextWriter.Null, timeline.Clock);
        var ct = TestContext.Current.CancellationToken;

        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).Should().Be(Keystroke.Of('x'));
        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).IsEnter.Should().BeTrue();
        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).Should().Be(Keystroke.End);
    }

    [Fact]
    public async Task StreamKeys_ReadALineOnFromItsText_EscLeavingItOnlyWhereItCan()
    {
        var keys = new StreamKeys(new StringReader("b\u001bc\u001bd\n"), timeline.Clock);

        (await BoundedAsync(LineAsync(keys, "a", canGoBack: true))).Should().Be(new Line("ab", true));
        (await BoundedAsync(LineAsync(keys))).Should().Be(new Line("cd", false));
    }

    [Fact]
    public async Task TerminalKeys_ReadALine_ShowingItAsItIsEdited()
    {
        var console = new FakeConsole("") { Width = 10 };
        console.Press("bd", new ConsoleKeyInfo('\0', ConsoleKey.LeftArrow, false, false, false), "c\r");
        await using var output = new StringWriter();
        await output.WriteAsync("Say? ".AsMemory(), TestContext.Current.CancellationToken);

        (await BoundedAsync(LineAsync(new TerminalKeys(console, output, timeline.Clock), "a", prompt: "Say? "))).Should().Be(new Line("abcd", false));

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

        await BoundedAsync(LineAsync(new TerminalKeys(console, output, timeline.Clock), "abcdefgh", prompt: "? "));

        var screen = new Screen(6);
        screen.Write(output.ToString());
        screen.Rows.Should().Equal("? abcd", "efgh", "");
        screen.Cursor.Should().Be((2, 0));
    }

    /// <summary>Lets as much time pass as keys wait for the rest of an escape sequence.</summary>
    private async Task NothingFollowsAsync()
    {
        for (var waited = TimeSpan.Zero; waited < TimeSpan.FromMilliseconds(100); waited += TerminalKeys.Poll)
        {
            await timeline.ExpectAsync(new TimerArmed(TerminalKeys.Poll));
            timeline.Clock.Advance(TerminalKeys.Poll);
            await timeline.ExpectAsync(new TimerFired(TerminalKeys.Poll));
        }
    }

    [Theory]
    [InlineData("x\u001b")]
    [InlineData("x\u001b\u001b")]
    public async Task TerminalKeys_EscAlone_LeavesALine(string typed)
    {
        var line = LineAsync(new TerminalKeys(new FakeConsole(typed), TextWriter.Null, timeline.Clock), canGoBack: true);
        await NothingFollowsAsync();

        (await BoundedAsync(line)).Should().Be(new Line("x", true));
    }

    [Fact]
    public async Task TerminalKeys_EscAlone_DoesNothingInALineItCantLeave()
    {
        var console = new FakeConsole("x\u001b");
        var line = LineAsync(new TerminalKeys(console, TextWriter.Null, timeline.Clock));
        await NothingFollowsAsync();
        console.Press("y\r");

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
        => (await BoundedAsync(LineAsync(new TerminalKeys(new FakeConsole(typed), TextWriter.Null, timeline.Clock), canGoBack: true)))
            .Should().Be(new Line("ab", false));

    [Theory]
    [InlineData("a\u001b", "[1;9Db\r")]
    [InlineData("a\u001b[", "1;9Db\r")]
    [InlineData("a\u001b[1;", "9Db\r")]
    public async Task TerminalKeys_AnUnknownEscapeSequenceInTwoReads_ChangesNothing(string first, string rest)
    {
        var console = new FakeConsole(first);
        var line = LineAsync(new TerminalKeys(console, TextWriter.Null, timeline.Clock), canGoBack: true);
        await timeline.ExpectAsync(new TimerArmed(TerminalKeys.Poll));
        console.Press(rest);
        timeline.Clock.Advance(TerminalKeys.Poll);

        (await BoundedAsync(line)).Should().Be(new Line("ab", false));
    }

    [Fact]
    public async Task TerminalKeys_ASequenceTheConsoleReadsAsAltAndItsFirstCharacter_ChangesNothing()
    {
        var console = new FakeConsole("a");
        console.Press(new ConsoleKeyInfo('[', default, false, true, false), "1;9Db\r");

        (await BoundedAsync(LineAsync(new TerminalKeys(console, TextWriter.Null, timeline.Clock)))).Should().Be(new Line("ab", false));
    }

    [Fact]
    public async Task TerminalKeys_AfterASequenceThatNeverEnds_TheNextKeyIsTyped()
    {
        var console = new FakeConsole("a\u001b[");
        var line = LineAsync(new TerminalKeys(console, TextWriter.Null, timeline.Clock), canGoBack: true);
        await NothingFollowsAsync();
        console.Press("b\r");

        (await BoundedAsync(line)).Should().Be(new Line("ab", false));
    }

    [Theory]
    [InlineData("a\u001b[1\r")]
    [InlineData("a\u001b[1\u001b[2D\r")]
    [InlineData("a\u001b[1\u007f\r")]
    public async Task TerminalKeys_AControlKeyCutsASequenceShort_AndCounts(string typed)
        => (await BoundedAsync(LineAsync(new TerminalKeys(new FakeConsole(typed), TextWriter.Null, timeline.Clock))))
            .Should().Be(new Line("a", false));

    [Fact]
    public async Task TerminalKeys_APaste_GoesIntoTheLineWithItsLineBreaks_AndOnlyATypedEnterEndsIt()
    {
        var console = new FakeConsole("a\u001b[200~one\r\rtwo\u001b[1;9D\u0004\n\u001b[201~!\rs");
        var keys = new TerminalKeys(console, TextWriter.Null, timeline.Clock);

        (await BoundedAsync(LineAsync(keys, canGoBack: true))).Should().Be(new Line("aone\n\ntwo\n!", false));
        (await BoundedAsync(keys.ReadKeyAsync(null, TestContext.Current.CancellationToken))).Should().Be(Keystroke.Of('s'));
    }

    [Theory]
    [InlineData("\u001b[200~n\ry\r\u001b[201~s")]
    [InlineData("\u001b[110us")]
    public async Task TerminalKeys_APasteOrAnUnknownSequence_IsNoKey(string typed)
        => (await BoundedAsync(new TerminalKeys(new FakeConsole(typed), TextWriter.Null, timeline.Clock)
                .ReadKeyAsync(Tick, TestContext.Current.CancellationToken)))
            .Should().Be(Keystroke.Of('s'));

    [Fact]
    public async Task TerminalKeys_HaveTheTerminalMarkPastes_OnlyWhileTheyRead()
    {
        await using var output = new StringWriter();
        var keys = new TerminalKeys(new FakeConsole("xy\r"), output, timeline.Clock);

        await BoundedAsync(keys.ReadKeyAsync(null, TestContext.Current.CancellationToken));
        output.ToString().Should().Be("\u001b[?2004h\u001b[?2004l");

        await BoundedAsync(LineAsync(keys));
        output.ToString().Should().StartWith("\u001b[?2004h\u001b[?2004l\u001b[?2004h ").And.EndWith("\n\u001b[?2004l");
    }

    [Fact]
    public async Task TerminalKeys_Cancelled_StopTheMarking()
    {
        using var stop = new CancellationTokenSource();
        await using var output = new StringWriter();
        var read = new TerminalKeys(new FakeConsole(""), output, timeline.Clock).ReadKeyAsync(Tick, stop.Token);
        await timeline.ExpectAsync(new TimerArmed(TerminalKeys.Poll));
        await stop.CancelAsync();

        await Task.WhenAny(read).WaitAsync(Timeline.DefaultSilenceLimit, TestContext.Current.CancellationToken);

        read.IsCanceled.Should().BeTrue();
        output.ToString().Should().EndWith("\u001b[?2004l");
    }

    [Fact]
    public async Task TerminalKeys_AnEscWithAKeyRightBehindIt_IsThatKeyWithAlt()
        => (await BoundedAsync(LineAsync(new TerminalKeys(new FakeConsole("one two\u001bb\u001bbx\r"), TextWriter.Null, timeline.Clock), canGoBack: true)))
            .Should().Be(new Line("xone two", false));

    [Fact]
    public async Task TerminalKeys_AnEscRightBeforeAnArrow_MovesByWord()
    {
        var console = new FakeConsole("one two\u001b");
        console.Press(new ConsoleKeyInfo('\0', ConsoleKey.LeftArrow, false, false, false), "x\r");

        (await BoundedAsync(LineAsync(new TerminalKeys(console, TextWriter.Null, timeline.Clock), canGoBack: true)))
            .Should().Be(new Line("one xtwo", false));
    }

    [Fact]
    public async Task TerminalKeys_CtrlDInALine_EndsTheInput()
        => (await BoundedAsync(LineAsync(new TerminalKeys(new FakeConsole("x\u0004"), TextWriter.Null, timeline.Clock)))).Should().BeNull();

    [Fact]
    public async Task TerminalKeys_WaitForAKeyUntilTheTimeout()
    {
        var console = new FakeConsole("");
        var keys = new TerminalKeys(console, TextWriter.Null, timeline.Clock);

        var read = keys.ReadKeyAsync(Tick, TestContext.Current.CancellationToken);
        await timeline.ExpectAsync(new TimerArmed(TerminalKeys.Poll));
        timeline.Clock.Advance(TerminalKeys.Poll);
        await timeline.ExpectAsync(new TimerFired(TerminalKeys.Poll), new TimerArmed(TerminalKeys.Poll));
        console.Press("y");
        timeline.Clock.Advance(TerminalKeys.Poll);

        (await BoundedAsync(read)).Should().Be(Keystroke.Of('y'));

        var late = keys.ReadKeyAsync(Tick, TestContext.Current.CancellationToken);
        await timeline.ExpectAsync(new TimerFired(TerminalKeys.Poll), new TimerArmed(TerminalKeys.Poll));
        timeline.Clock.Advance(Tick - TerminalKeys.Poll);
        await timeline.ExpectAsync(new TimerFired(TerminalKeys.Poll), new TimerArmed(TerminalKeys.Poll));
        timeline.Clock.Advance(TerminalKeys.Poll);

        (await BoundedAsync(late)).Should().Be(Keystroke.Timeout);
    }

    private sealed class FakeConsole : IConsole
    {
        private readonly BlockingCollection<ConsoleKeyInfo> waiting = [];

        public FakeConsole(string keys) => Press(keys);

        public bool IsInputRedirected => false;

        public TextReader In => TextReader.Null;

        public bool KeyAvailable => waiting.Count > 0;

        public int Width { get; init; } = 80;

        public ConsoleKeyInfo ReadKey()
            => waiting.TryTake(out var key, Timeline.DefaultSilenceLimit) ? key : throw new TimeoutException("no key came");

        public void Press(params object[] keys)
        {
            foreach (var key in keys.SelectMany(key => key is string typed ? typed.Select(Typed) : [(ConsoleKeyInfo)key]))
                waiting.Add(key);
        }

        private static ConsoleKeyInfo Typed(char key) => new(key, default, false, false, false);
    }
}
