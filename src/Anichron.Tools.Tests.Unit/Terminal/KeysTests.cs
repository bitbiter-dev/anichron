using Anichron.Testing.Time;
using Anichron.Tools.Terminal;

namespace Anichron.Tools.Tests.Unit.Terminal;

public sealed class KeysTests : IAsyncDisposable
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);

    private readonly Timeline timeline = new();

    public ValueTask DisposeAsync() => timeline.DisposeAsync();

    private static Task<T> BoundedAsync<T>(Task<T> task) => task.WaitAsync(Timeline.DefaultSilenceLimit, TestContext.Current.CancellationToken);

    [Fact]
    public async Task StreamKeys_ReadKeysAndLinesInTurn_ThenTheEnd()
    {
        var keys = new StreamKeys(new StringReader("ab\r\nline one\nrest"), timeline.Clock);
        var ct = TestContext.Current.CancellationToken;

        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).Should().Be(Keystroke.Of('a'));
        (await BoundedAsync(keys.ReadKeyAsync(Tick, ct))).Should().Be(Keystroke.Of('b'));
        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).IsEnter.Should().BeTrue();
        (await BoundedAsync(keys.ReadLineAsync(ct))).Should().Be("");
        (await BoundedAsync(keys.ReadLineAsync(ct))).Should().Be("line one");
        (await BoundedAsync(keys.ReadLineAsync(ct))).Should().BeNull("a line the input ends in is no answer");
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
        var keys = new TerminalKeys(console, timeline.Clock);
        var ct = TestContext.Current.CancellationToken;

        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).Should().Be(Keystroke.Of('x'));
        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).IsEnter.Should().BeTrue();
        (await BoundedAsync(keys.ReadKeyAsync(null, ct))).Should().Be(Keystroke.End);
    }

    [Fact]
    public async Task TerminalKeys_ReadALine()
    {
        var console = new FakeConsole("", "a line");

        (await BoundedAsync(new TerminalKeys(console, timeline.Clock).ReadLineAsync(TestContext.Current.CancellationToken))).Should().Be("a line");
    }

    [Fact]
    public async Task TerminalKeys_WaitForAKeyUntilTheTimeout()
    {
        var console = new FakeConsole("");
        var keys = new TerminalKeys(console, timeline.Clock);

        var read = keys.ReadKeyAsync(Tick, TestContext.Current.CancellationToken);
        await timeline.ExpectAsync(new TimerArmed(TerminalKeys.Poll));
        timeline.Clock.Advance(TerminalKeys.Poll);
        await timeline.ExpectAsync(new TimerFired(TerminalKeys.Poll), new TimerArmed(TerminalKeys.Poll));
        console.Keys.Enqueue('y');
        timeline.Clock.Advance(TerminalKeys.Poll);

        (await BoundedAsync(read)).Should().Be(Keystroke.Of('y'));

        var late = keys.ReadKeyAsync(Tick, TestContext.Current.CancellationToken);
        await timeline.ExpectAsync(new TimerFired(TerminalKeys.Poll), new TimerArmed(TerminalKeys.Poll));
        timeline.Clock.Advance(Tick - TerminalKeys.Poll);
        await timeline.ExpectAsync(new TimerFired(TerminalKeys.Poll), new TimerArmed(TerminalKeys.Poll));
        timeline.Clock.Advance(TerminalKeys.Poll);

        (await BoundedAsync(late)).Should().Be(Keystroke.Timeout);
    }

    private sealed class FakeConsole(string keys, params string[] lines) : IConsole
    {
        public Queue<char> Keys { get; } = new(keys);

        public Queue<string> Lines { get; } = new(lines);

        public bool IsInputRedirected => false;

        public TextReader In => TextReader.Null;

        public bool KeyAvailable => Keys.Count > 0;

        public char ReadKey() => Keys.Dequeue();

        public string? ReadLine() => Lines.Dequeue();
    }
}
