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

    public static Keystroke Of(char key) => new(key, false, false);
}

/// <summary>The maintainer's keys and lines.</summary>
internal interface IKeys
{
    /// <summary>The next key, unechoed.</summary>
    /// <param name="timeout">How long to wait for it; <c>null</c> waits for good.</param>
    /// <param name="ct">A signal.</param>
    Task<Keystroke> ReadKeyAsync(TimeSpan? timeout, CancellationToken ct);

    /// <summary>The next line, echoed, or <c>null</c> when the input ends first.</summary>
    /// <param name="ct">A signal.</param>
    Task<string?> ReadLineAsync(CancellationToken ct);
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

    public async Task<string?> ReadLineAsync(CancellationToken ct)
    {
        var line = new StringBuilder();
        while (await ReadKeyAsync(null, ct) is { Ended: false } read)
        {
            if (read.Key == '\n')
                return line.ToString();
            line.Append(read.Key);
        }

        return null;
    }
}

/// <summary>Keys from a terminal, one key press at a time; Ctrl-D ends the input.</summary>
/// <param name="console">The terminal.</param>
/// <param name="clock">Times a timeout.</param>
internal sealed class TerminalKeys(IConsole console, TimeProvider clock) : IKeys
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

        var key = await Task.Run(console.ReadKey, ct).WaitAsync(ct);
        return key == '\u0004' ? Keystroke.End : Keystroke.Of(key);
    }

    public Task<string?> ReadLineAsync(CancellationToken ct) => Task.Run(console.ReadLine, ct).WaitAsync(ct);
}

/// <summary>The process's console.</summary>
internal interface IConsole
{
    bool IsInputRedirected { get; }

    TextReader In { get; }

    bool KeyAvailable { get; }

    char ReadKey();

    string? ReadLine();
}
