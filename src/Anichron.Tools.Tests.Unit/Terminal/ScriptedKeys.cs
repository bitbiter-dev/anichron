using Anichron.Tools.Terminal;

namespace Anichron.Tools.Tests.Unit.Terminal;

/// <summary>
/// Keys typed ahead: <c>\n</c> is Enter, <see cref="Tick"/> a tick that passes with no key, and an action runs when the
/// keys reach it; one that signals ends the read it runs in. A read past the last key is the end of the input.
/// </summary>
/// <param name="steps">Strings of keys and actions, in order.</param>
internal sealed class ScriptedKeys(params object[] steps) : IKeys
{
    public const char Tick = '⏱';

    private readonly Queue<object> queue = new(steps.SelectMany(step => step is string keys ? keys.Select(c => (object)c) : [step]));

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

    public async Task<string?> ReadLineAsync(CancellationToken ct)
    {
        var line = "";
        while (await ReadKeyAsync(null, ct) is { Ended: false } read)
        {
            if (read.IsEnter)
                return line;
            line += read.Key;
        }

        return null;
    }
}
