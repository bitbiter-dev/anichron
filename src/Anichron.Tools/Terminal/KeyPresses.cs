using System.Text;

namespace Anichron.Tools.Terminal;

/// <summary>What a person put in: a key or a paste.</summary>
/// <param name="Key">The key; none for a paste.</param>
/// <param name="Pasted">The text; <c>null</c> for a key.</param>
internal readonly record struct Entry(ConsoleKeyInfo Key, string? Pasted);

/// <summary>
/// The key presses and pastes in what the console reads. The console hands on an escape sequence it doesn't know, or that
/// arrives in parts, one character at a time; here it is put together again, and counts for nothing.
/// </summary>
/// <param name="console">The terminal, which marks its pastes.</param>
/// <param name="clock">Times the waits.</param>
internal sealed class KeyPresses(IConsole console, TimeProvider clock)
{
    private const string pasteStart = "200~";
    private const string pasteEnd = "201~";

    /// <summary>The key that cut a sequence short.</summary>
    private ConsoleKeyInfo? next;

    public static TimeSpan Poll => TimeSpan.FromMilliseconds(10);

    /// <summary>How long after an Esc the key it belongs to may come.</summary>
    private static TimeSpan EscGap => TimeSpan.FromMilliseconds(50);

    /// <summary>How long after its last character the rest of an escape sequence may come; within a paste, any time.</summary>
    private static TimeSpan SequenceGap => TimeSpan.FromSeconds(1);

    /// <summary>The next key or paste, or <c>null</c> when none starts by the deadline.</summary>
    /// <param name="deadline">When to give up; <c>null</c> waits for good.</param>
    /// <param name="ct">A signal.</param>
    public async Task<Entry?> NextAsync(DateTimeOffset? deadline, CancellationToken ct)
    {
        while (await ComesByAsync(deadline, ct))
        {
            var (key, sequence) = await ReadAsync(pasting: false, ct);
            if (sequence is null)
                return new Entry(key, null);
            if (sequence == pasteStart)
                return new Entry(default, await PastedAsync(ct));
        }

        return null;
    }

    private async Task<string> PastedAsync(CancellationToken ct)
    {
        var text = new StringBuilder();
        while (await ReadAsync(pasting: true, ct) is var (key, sequence) && sequence != pasteEnd)
        {
            if (sequence is null)
                text.Append(key.KeyChar);
        }

        return text.ToString();
    }

    /// <summary>A key, with Alt when an Esc came right before it; or what follows the start of an escape sequence.</summary>
    /// <param name="pasting">Whether it is within a paste.</param>
    /// <param name="ct">A signal.</param>
    private async Task<(ConsoleKeyInfo Key, string? Sequence)> ReadAsync(bool pasting, CancellationToken ct)
    {
        var key = await PressedAsync(ct);
        while (Keystroke.Of(key.KeyChar).IsEscape && await FollowsAsync(EscGap, pasting, ct))
            key = WithAlt(await PressedAsync(ct));
        return StartsSequence(key) ? (default, await SequenceAsync(pasting, ct)) : (key, null);
    }

    private async Task<string> SequenceAsync(bool pasting, CancellationToken ct)
    {
        var sequence = new StringBuilder();
        while (await FollowsAsync(SequenceGap, pasting, ct))
        {
            var key = await PressedAsync(ct);
            if (StartsSequence(key) || key.KeyChar is < ' ' or > '~')
            {
                next = key;
                break;
            }

            sequence.Append(key.KeyChar);
            if (key.KeyChar >= '@')
                break;
        }

        return sequence.ToString();
    }

    private static bool StartsSequence(ConsoleKeyInfo key) => key.Modifiers.HasFlag(ConsoleModifiers.Alt) && key.KeyChar is '[' or 'O';

    private static ConsoleKeyInfo WithAlt(ConsoleKeyInfo key)
        => new(key.KeyChar, key.Key, key.Modifiers.HasFlag(ConsoleModifiers.Shift), true, key.Modifiers.HasFlag(ConsoleModifiers.Control));

    private Task<bool> FollowsAsync(TimeSpan gap, bool pasting, CancellationToken ct)
        => ComesByAsync(pasting ? null : clock.GetUtcNow() + gap, ct);

    private async Task<bool> ComesByAsync(DateTimeOffset? deadline, CancellationToken ct)
    {
        while (deadline is { } end && next is null && !console.KeyAvailable)
        {
            if (clock.GetUtcNow() >= end)
                return false;
            await Task.Delay(Poll, clock, ct);
        }

        return true;
    }

    private async Task<ConsoleKeyInfo> PressedAsync(CancellationToken ct)
    {
        var key = next ?? await Task.Run(console.ReadKey, ct).WaitAsync(ct);
        next = null;
        return key;
    }
}
