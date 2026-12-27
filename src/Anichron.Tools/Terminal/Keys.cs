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

/// <summary>
/// Keys from a terminal, one key press at a time; Ctrl-D ends the input. A paste goes into a line and never ends it, and is
/// no key where one is asked for.
/// </summary>
/// <param name="console">The terminal.</param>
/// <param name="output">Shows the line being typed.</param>
/// <param name="clock">Times a timeout.</param>
internal sealed class TerminalKeys(IConsole console, TextWriter output, TimeProvider clock) : IKeys
{
    private const string markPastes = "\u001b[?2004h";
    private const string leavePastes = "\u001b[?2004l";

    private readonly KeyPresses presses = new(console, clock, Poll);

    public static TimeSpan Poll => TimeSpan.FromMilliseconds(10);

    public Task<Keystroke> ReadKeyAsync(TimeSpan? timeout, CancellationToken ct)
        => MarkingPastesAsync(async () =>
        {
            var deadline = clock.GetUtcNow() + timeout;
            while (await presses.NextAsync(deadline, ct) is { } press)
            {
                if (press.Pasted is null)
                    return Keystroke.Of(press.Key.KeyChar) is { IsCtrlD: false } key ? key : Keystroke.End;
            }

            return Keystroke.Timeout;
        });

    public Task<Line?> ReadLineAsync(string prompt, string text, bool canGoBack, CancellationToken ct)
        => MarkingPastesAsync(() => EditedAsync(new LineEditor(prompt, text), canGoBack, ct));

    private async Task<Line?> EditedAsync(LineEditor editor, bool canGoBack, CancellationToken ct)
    {
        while (true)
        {
            await ShowAsync(editor.Draw(console.Width));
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
                await ShowAsync($"{editor.Draw(console.Width)}\n");
                return new Line(editor.Text, key.IsEscape);
            }
            else
            {
                editor.Press(pressed);
            }
        }
    }

    /// <summary>Has the terminal mark where a paste starts and ends, only while a read lasts: a program run between two reads may ask at the terminal itself.</summary>
    /// <typeparam name="T">What is read.</typeparam>
    /// <param name="read">The read.</param>
    private async Task<T> MarkingPastesAsync<T>(Func<Task<T>> read)
    {
        await ShowAsync(markPastes);
        try
        {
            return await read();
        }
        finally
        {
            await ShowAsync(leavePastes);
        }
    }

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
