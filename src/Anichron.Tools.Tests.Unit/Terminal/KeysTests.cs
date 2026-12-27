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

    [Theory]
    [InlineData(true, "x\u001b", "x", true)]
    [InlineData(false, "x\u001by\n", "xy", false)]
    public async Task TerminalKeys_EscLeavesALineOnlyWhereItCan(bool canGoBack, string typed, string text, bool wentBack)
        => (await BoundedAsync(LineAsync(
                new TerminalKeys(new FakeConsole(typed) { TypesSlowly = true }, TextWriter.Null, timeline.Clock), canGoBack: canGoBack)))
            .Should().Be(new Line(text, wentBack));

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
        public FakeConsole(string keys) => Press(keys);

        public Queue<ConsoleKeyInfo> Keys { get; } = new();

        public bool IsInputRedirected => false;

        public TextReader In => TextReader.Null;

        /// <summary>No key ever waits behind another.</summary>
        public bool TypesSlowly { get; init; }

        public bool KeyAvailable => !TypesSlowly && Keys.Count > 0;

        public int Width { get; init; } = 80;

        public ConsoleKeyInfo ReadKey() => Keys.Dequeue();

        public void Press(params object[] keys)
        {
            foreach (var key in keys.SelectMany(key => key is string typed ? typed.Select(Typed) : [(ConsoleKeyInfo)key]))
                Keys.Enqueue(key);
        }

        private static ConsoleKeyInfo Typed(char key) => new(key, default, false, false, false);
    }
}
