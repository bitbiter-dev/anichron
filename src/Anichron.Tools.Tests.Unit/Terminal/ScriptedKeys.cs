using Anichron.Tools.Terminal;

namespace Anichron.Tools.Tests.Unit.Terminal;

/// <summary>
/// Keys typed ahead: <c>\n</c> is Enter, <see cref="Tick"/> a tick that passes with no key, and an action runs when the
/// keys reach it; one that signals ends the read it runs in. A <see cref="Paste"/> goes into a line, and is no key. A read past the last key is the end of the input.
/// </summary>
/// <param name="steps">Strings of keys, pastes and actions, in order.</param>
internal sealed class ScriptedKeys(params object[] steps) : IKeys
{
    public const char Tick = '⏱';

    public const char Esc = '\u001b';

    /// <summary>Empties the line it is typed in.</summary>
    public const char Clear = '\u0015';

    private readonly Queue<object> queue = new(steps.SelectMany(step => step is string keys ? keys.Select(c => (object)c) : [step]));

    public bool IsLent { get; private set; }

    public Task<Keystroke> ReadKeyAsync(TimeSpan? timeout, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        while (queue.TryDequeue(out var next))
        {
            if (next is Action action)
            {
                action();
                ct.ThrowIfCancellationRequested();
            }

            if (next is Tick && timeout is not null)
                return Task.FromResult(Keystroke.Timeout);
            if (next is char key and not Tick)
                return Task.FromResult(Keystroke.Of(key));
        }

        return Task.FromResult(Keystroke.End);
    }

    public async Task<Line?> ReadLineAsync(string prompt, string text, bool canGoBack, CancellationToken ct)
    {
        var line = text;
        while (true)
        {
            while (queue.TryPeek(out var next) && next is Paste paste)
            {
                line += paste.Text;
                queue.Dequeue();
            }

            var read = await ReadKeyAsync(null, ct);
            if (read.Ended)
                return null;
            if (read.IsEnter)
                return new Line(line, false);
            if (read.IsEscape && canGoBack)
                return new Line(line, true);
            if (!read.IsEscape)
                line = read.Key == Clear ? "" : line + read.Key;
        }
    }

    public async Task<T> LendAsync<T>(Func<Task<T>> program)
    {
        IsLent = true;
        try
        {
            return await program();
        }
        finally
        {
            IsLent = false;
        }
    }

    /// <summary>What a paste puts in at once.</summary>
    /// <param name="Text">The text, its line breaks as <c>\n</c>.</param>
    internal sealed record Paste(string Text);
}
