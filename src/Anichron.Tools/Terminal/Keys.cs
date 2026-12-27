using System.Text;
using System.Threading.Channels;

namespace Anichron.Tools.Terminal;

/// <summary>One read of a key: the key, no key within the timeout, or the end of the input.</summary>
/// <param name="Key">The key read.</param>
/// <param name="TimedOut">No key came within the timeout.</param>
/// <param name="Ended">The input ended.</param>
internal readonly record struct Keystroke(char Key, bool TimedOut, bool Ended)
{
    public static Keystroke End => default(Keystroke) with { Ended = true };

    public static Keystroke Timeout => default(Keystroke) with { TimedOut = true };

    public bool IsEnter => Key is '\n' or '\r';

    public bool IsEscape => Key == '\u001b';

    public bool IsCtrlD => Key == '\u0004';

    public static Keystroke Of(char key) => new(key, false, false);
}

/// <summary>A line read: its text, and whether Esc left it rather than Enter.</summary>
/// <param name="Text">What was typed.</param>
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
}

/// <summary>Keys from a piped input, read as they arrive.</summary>
internal sealed class StreamKeys : IKeys
{
    private readonly Channel<char> chars = Channel.CreateUnbounded<char>();
    private readonly TimeProvider clock;

    /// <summary>Starts reading <paramref name="input"/>.</summary>
    /// <param name="input">The input.</param>
    /// <param name="clock">Times a timeout.</param>
    public StreamKeys(TextReader input, TimeProvider clock)
    {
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
        var line = new StringBuilder(text);
        while (await ReadKeyAsync(null, ct) is { Ended: false } read)
        {
            if (read.Key == '\n')
                return new Line(line.ToString(), false);
            if (!read.IsEscape)
                line.Append(read.Key);
            else if (canGoBack)
                return new Line(line.ToString(), true);
        }

        return null;
    }
}

/// <summary>Keys from a terminal, one key press at a time; Ctrl-D ends the input.</summary>
/// <param name="console">The terminal.</param>
/// <param name="output">Shows the line being typed.</param>
/// <param name="clock">Times a timeout.</param>
internal sealed class TerminalKeys(IConsole console, TextWriter output, TimeProvider clock) : IKeys
{
    public static TimeSpan Poll => TimeSpan.FromMilliseconds(10);

    public async Task<Keystroke> ReadKeyAsync(TimeSpan? timeout, CancellationToken ct)
    {
        if (timeout is { } wait)
        {
            var deadline = clock.GetUtcNow() + wait;
            while (!console.KeyAvailable)
            {
                if (clock.GetUtcNow() >= deadline)
                    return Keystroke.Timeout;
                await Task.Delay(Poll, clock, ct);
            }
        }

        var key = Keystroke.Of((await PressedAsync(ct)).KeyChar);
        return key.IsCtrlD ? Keystroke.End : key;
    }

    public async Task<Line?> ReadLineAsync(string prompt, string text, bool canGoBack, CancellationToken ct)
    {
        var editor = new LineEditor(prompt, text);
        while (true)
        {
            await ShowAsync(editor.Draw(console.Width));
            var pressed = await PressedAsync(ct);
            if (Keystroke.Of(pressed.KeyChar).IsEscape && console.KeyAvailable)
                pressed = WithAlt(await PressedAsync(ct));
            var key = Keystroke.Of(pressed.KeyChar);
            if (key.IsCtrlD)
                return null;
            if (key.IsEnter || (key.IsEscape && canGoBack))
            {
                editor.MoveToEnd();
                await ShowAsync($"{editor.Draw(console.Width)}\n");
                return new Line(editor.Text, key.IsEscape);
            }

            editor.Press(pressed);
        }
    }

    /// <summary>
    /// The key an Esc right before it makes: a terminal sends Option as an Esc before the key, and the console reads the
    /// two apart when more keys wait.
    /// </summary>
    /// <param name="key">The key after the Esc.</param>
    private static ConsoleKeyInfo WithAlt(ConsoleKeyInfo key)
        => new(key.KeyChar, key.Key, key.Modifiers.HasFlag(ConsoleModifiers.Shift), true, key.Modifiers.HasFlag(ConsoleModifiers.Control));

    private Task<ConsoleKeyInfo> PressedAsync(CancellationToken ct) => Task.Run(console.ReadKey, ct).WaitAsync(ct);

    private Task ShowAsync(string drawing) => output.WriteAsync(drawing.AsMemory(), CancellationToken.None);
}

/// <summary>The process's console.</summary>
internal interface IConsole
{
    bool IsInputRedirected { get; }

    TextReader In { get; }

    bool KeyAvailable { get; }

    /// <summary>Its columns.</summary>
    int Width { get; }

    ConsoleKeyInfo ReadKey();
}
