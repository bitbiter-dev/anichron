using System.Text;

namespace Anichron.Tools.Terminal;

/// <summary>What a person put in: a key or a paste.</summary>
/// <param name="Key">The key; none for a paste.</param>
/// <param name="Pasted">The text; <c>null</c> for a key.</param>
internal readonly record struct Entry(ConsoleKeyInfo Key, string? Pasted);

/// <summary>
/// The key presses and pastes in what the console reads. The console hands on an escape sequence it doesn't know, or that
/// arrives in parts, one character at a time; here it is put together again, and counts for nothing. Of a sequence whose
/// first part ends after its "[" the console drops the Esc, so a paste's marker counts without it too.
/// </summary>
/// <param name="console">The terminal, which marks its pastes.</param>
/// <param name="clock">Times the waits.</param>
internal sealed class KeyPresses(IConsole console, TimeProvider clock)
{
    private const string pasteStart = "200~";
    private const string pasteEnd = "201~";

    /// <summary>The keys read too far, the next one on top.</summary>
    private readonly Stack<ConsoleKeyInfo> unread = new();

    public static TimeSpan Poll => TimeSpan.FromMilliseconds(10);

    /// <summary>How long after an Esc the key it belongs to may come.</summary>
    private static TimeSpan EscGap => TimeSpan.FromMilliseconds(50);

    /// <summary>How long after its last character the rest of an escape sequence that starts as a paste's marker may come; within a paste, any time.</summary>
    private static TimeSpan SequenceGap => TimeSpan.FromSeconds(1);

    private bool HasKey => unread.Count > 0 || console.KeyAvailable;

    /// <summary>The next key or paste, or <c>null</c> when none starts by the deadline.</summary>
    /// <param name="deadline">When to give up; <c>null</c> waits for good.</param>
    /// <param name="ct">A signal.</param>
    public async Task<Entry?> NextAsync(DateTimeOffset? deadline, CancellationToken ct)
    {
        while (await ComesByAsync(deadline, ct))
        {
            var (key, sequence) = await ReadAsync(pasting: false, ct);
            if (sequence == pasteStart || (sequence is null && await StartsPasteAsync(key, ct)))
                return new Entry(default, await PastedAsync(ct));
            if (sequence is null)
                return new Entry(key, null);
        }

        return null;
    }

    /// <summary>Whether <paramref name="key"/> starts a paste's marker without its Esc; if not, what came behind it is still to be read.</summary>
    /// <param name="key">The key.</param>
    /// <param name="ct">A signal.</param>
    private async Task<bool> StartsPasteAsync(ConsoleKeyInfo key, CancellationToken ct)
    {
        if (key.KeyChar != '[')
            return false;

        var behind = new Stack<ConsoleKeyInfo>();
        while (behind.Count < pasteStart.Length && await FollowsAsync(SequenceGap, pasting: false, ct))
        {
            behind.Push(await PressedAsync(ct));
            if (behind.Peek().KeyChar != pasteStart[behind.Count - 1])
                break;
        }

        if (behind.Reverse().Select(one => one.KeyChar).SequenceEqual(pasteStart))
            return true;
        while (behind.TryPop(out var one))
            unread.Push(one);
        return false;
    }

    private async Task<string> PastedAsync(CancellationToken ct)
    {
        const string endWithoutEsc = $"[{pasteEnd}";
        var text = new StringBuilder();
        while (await ReadAsync(pasting: true, ct) is var (key, sequence) && sequence != pasteEnd)
        {
            if (sequence is not null)
                continue;
            text.Append(key.KeyChar);
            if (!HasKey && text.ToString().EndsWith(endWithoutEsc, StringComparison.Ordinal))
                return text.ToString()[..^endWithoutEsc.Length];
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
        if (!StartsSequence(key))
            return (key, null);

        var gap = key.KeyChar == '[' ? SequenceGap : EscGap;
        return (default, await SequenceAsync(gap, pasting, ct));
    }

    private async Task<string> SequenceAsync(TimeSpan gap, bool pasting, CancellationToken ct)
    {
        var sequence = new StringBuilder();
        while (await FollowsAsync(gap, pasting, ct))
        {
            var key = await PressedAsync(ct);
            if (StartsSequence(key) || key.KeyChar is < ' ' or > '~')
            {
                unread.Push(key);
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
        while (deadline is { } end && !HasKey)
        {
            if (clock.GetUtcNow() >= end)
                return false;
            await Task.Delay(Poll, clock, ct);
        }

        return true;
    }

    private async Task<ConsoleKeyInfo> PressedAsync(CancellationToken ct)
        => unread.TryPop(out var key) ? key : await Task.Run(console.ReadKey, ct).WaitAsync(ct);
}
