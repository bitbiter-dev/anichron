using System.Text;
using System.Threading.Channels;

namespace Anichron.Tools.Terminal;

/// <summary>One read of a key: the key, no key within the timeout, or the end of the input.</summary>
/// <param name="Key">The key read.</param>
/// <param name="TimedOut">No key came within the timeout.</param>
/// <param name="Ended">The input ended.</param>
internal readonly record struct Keystroke(char Key, bool TimedOut, bool Ended)
{
    /// <summary>Empties the line typed so far.</summary>
    public const char CtrlU = '\u0015';

    public static Keystroke End => default(Keystroke) with { Ended = true };

    public static Keystroke Timeout => default(Keystroke) with { TimedOut = true };

    public bool IsEnter => Key is '\n' or '\r';

    public bool IsEscape => Key == '\u001b';

    public bool IsCtrlD => Key == '\u0004';

    public bool IsCtrlU => Key == CtrlU;

    public static Keystroke Of(char key) => new(key, false, false);
}

/// <summary>A line read: its text, and whether Esc left it rather than Enter.</summary>
/// <param name="Text">What was typed or pasted; only a paste has line breaks, each a <c>\n</c>.</param>
/// <param name="WentBack">Esc left it.</param>
internal sealed record Line(string Text, bool WentBack);

/// <summary>The maintainer's keys and lines.</summary>
internal interface IKeys
{
    /// <summary>The next key, unechoed.</summary>
    /// <param name="timeout">How long to wait for it; <c>null</c> waits for good.</param>
    /// <param name="ct">A signal.</param>
    Task<Keystroke> ReadKeyAsync(TimeSpan? timeout, CancellationToken ct);

    /// <summary>The next line, echoed, or <c>null</c> when the input ends first.</summary>
    /// <param name="prompt">What stands before it on its row, already shown.</param>
    /// <param name="text">The text it starts with.</param>
    /// <param name="canGoBack">Whether Esc leaves it; otherwise Esc does nothing.</param>
    /// <param name="ct">A signal.</param>
    Task<Line?> ReadLineAsync(string prompt, string text, bool canGoBack, CancellationToken ct);

    /// <summary>Runs a program that may itself ask at the terminal, which has it as a program expects it meanwhile.</summary>
    /// <typeparam name="T">What the program returns.</typeparam>
    /// <param name="program">The program.</param>
    Task<T> LendAsync<T>(Func<Task<T>> program);
}

/// <summary>Keys from a piped input, read as they arrive; what is typed for a line replaces the text it starts with.</summary>
internal sealed class StreamKeys : IKeys
{
    private readonly Channel<char> chars = Channel.CreateUnbounded<char>();
    private readonly TextWriter output;
    private readonly TimeProvider clock;

    /// <summary>Starts reading <paramref name="input"/>.</summary>
    /// <param name="input">The input.</param>
    /// <param name="output">Shows the text a line starts with.</param>
    /// <param name="clock">Times a timeout.</param>
    public StreamKeys(TextReader input, TextWriter output, TimeProvider clock)
    {
        this.output = output;
        this.clock = clock;
        _ = Task.Run(() =>
        {
            int c;
            while ((c = input.Read()) >= 0)
                chars.Writer.TryWrite((char)c);
            chars.Writer.Complete();
        });
    }

    public async Task<Keystroke> ReadKeyAsync(TimeSpan? timeout, CancellationToken ct)
    {
        using var limit = timeout is { } wait ? new CancellationTokenSource(wait, clock) : new CancellationTokenSource();
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, limit.Token);
        try
        {
            if (!await chars.Reader.WaitToReadAsync(either.Token))
                return Keystroke.End;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Keystroke.Timeout;
        }

        chars.Reader.TryRead(out var key);
        return Keystroke.Of(key);
    }

    public async Task<Line?> ReadLineAsync(string prompt, string text, bool canGoBack, CancellationToken ct)
    {
        StringBuilder? typed = null;
        if (text.Length > 0)
            await output.WriteAsync($"[{text}] ".AsMemory(), CancellationToken.None);
        while (await ReadKeyAsync(null, ct) is { Ended: false } read)
        {
            if (read.Key == '\n')
                return new Line(typed?.ToString() ?? text, false);
            if (read.IsEscape && canGoBack)
                return new Line(typed?.ToString() ?? text, true);
            if (read.IsCtrlU)
                typed = new StringBuilder();
            else if (!read.IsEscape)
                typed = (typed ?? new StringBuilder()).Append(read.Key);
        }

        return null;
    }

    public Task<T> LendAsync<T>(Func<Task<T>> program) => program();
}

/// <summary>
/// Keys from a terminal, one key press at a time; Ctrl-D ends the input. From its opening to its disposal the terminal
/// marks where a paste starts and ends: a paste goes into a line and never ends it, and is no key where one is asked for.
/// The shell a Ctrl-Z goes back to stops the marking, so the terminal is told again once the process goes on.
/// </summary>
internal sealed class TerminalKeys : IKeys, IAsyncDisposable
{
    private const string markPastes = "\u001b[?2004h";
    private const string stopMarkingPastes = "\u001b[?2004l";

    private readonly IConsole console;
    private readonly TextWriter output;
    private readonly TimeProvider clock;
    private readonly KeyPresses presses;
    private readonly IDisposable resumption;
    private string marking = markPastes;

    private TerminalKeys(IConsole console, TextWriter output, TimeProvider clock)
    {
        this.console = console;
        this.output = output;
        this.clock = clock;
        presses = new KeyPresses(console, clock);
        resumption = console.OnResume(() => output.Write(marking));
    }

    /// <summary>Starts reading a terminal's keys.</summary>
    /// <param name="console">The terminal.</param>
    /// <param name="output">Shows the line being typed.</param>
    /// <param name="clock">Times a timeout.</param>
    public static async Task<TerminalKeys> OpenAsync(IConsole console, TextWriter output, TimeProvider clock)
    {
        var keys = new TerminalKeys(console, output, clock);
        await keys.SwitchMarkingAsync(markPastes);
        return keys;
    }

    public async ValueTask DisposeAsync()
    {
        resumption.Dispose();
        await SwitchMarkingAsync(stopMarkingPastes);
    }

    public async Task<Keystroke> ReadKeyAsync(TimeSpan? timeout, CancellationToken ct)
    {
        var deadline = clock.GetUtcNow() + timeout;
        while (await presses.NextAsync(deadline, ct) is { } entry)
        {
            if (entry.Pasted is null)
                return Keystroke.Of(entry.Key.KeyChar) is { IsCtrlD: false } key ? key : Keystroke.End;
        }

        return Keystroke.Timeout;
    }

    public Task<Line?> ReadLineAsync(string prompt, string text, bool canGoBack, CancellationToken ct)
        => EditedAsync(new LineEditor(prompt, text), canGoBack, ct);

    public async Task<T> LendAsync<T>(Func<Task<T>> program)
    {
        await SwitchMarkingAsync(stopMarkingPastes);
        try
        {
            return await program();
        }
        finally
        {
            await SwitchMarkingAsync(markPastes);
        }
    }

    private async Task<Line?> EditedAsync(LineEditor editor, bool canGoBack, CancellationToken ct)
    {
        while (true)
        {
            await ShowAsync(editor.Draw(console.Width, console.Height));
            var (pressed, pasted) = (await presses.NextAsync(null, ct))!.Value;
            var key = Keystroke.Of(pressed.KeyChar);
            if (pasted is not null)
            {
                editor.Paste(pasted);
            }
            else if (key.IsCtrlD)
            {
                return null;
            }
            else if (key.IsEnter || (key.IsEscape && canGoBack))
            {
                editor.MoveToEnd();
                await ShowAsync($"{editor.Draw(console.Width, console.Height)}\n");
                return new Line(editor.Text, key.IsEscape);
            }
            else
            {
                editor.Press(pressed);
            }
        }
    }

    private Task SwitchMarkingAsync(string to)
    {
        marking = to;
        return ShowAsync(marking);
    }

    private Task ShowAsync(string drawing) => output.WriteAsync(drawing.AsMemory(), CancellationToken.None);
}

/// <summary>The process's console.</summary>
internal interface IConsole
{
    /// <summary>Calls back each time the process goes on after a stop, such as Ctrl-Z's, until what it returns is disposed.</summary>
    /// <param name="resumed">What to call.</param>
    IDisposable OnResume(Action resumed);

    bool IsInputRedirected { get; }

    bool IsOutputRedirected { get; }

    TextReader In { get; }

    bool KeyAvailable { get; }

    /// <summary>Its columns.</summary>
    int Width { get; }

    /// <summary>Its rows.</summary>
    int Height { get; }

    ConsoleKeyInfo ReadKey();
}
