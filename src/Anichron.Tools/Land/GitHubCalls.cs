namespace Anichron.Tools.Land;

/// <summary>Asks GitHub again while it cannot be reached, and says so.</summary>
/// <param name="clock">Every clock read and wait.</param>
/// <param name="poll">The wait between two tries.</param>
/// <param name="say">Where the tool's own lines go.</param>
/// <param name="log">Where what <c>gh</c> printed goes.</param>
internal sealed class GitHubCalls(TimeProvider clock, TimeSpan poll, TextWriter say, TextWriter log)
{
    public Task SayAsync(string message) => say.WriteLineAsync(message);

    public Task ShowAsync(string text) => log.WriteLineAsync(text);

    /// <summary>A call without an answer, as one that has one.</summary>
    /// <param name="call">The call.</param>
    public static async Task<object?> AnsweredAsync(Func<Task> call)
    {
        await call();
        return null;
    }

    /// <summary>Asks until GitHub answers.</summary>
    /// <typeparam name="T">The answer.</typeparam>
    /// <param name="call">The question.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="GitHubException"><c>gh</c> refused it, which was shown.</exception>
    public async Task<T> AskAsync<T>(Func<CancellationToken, Task<T>> call, CancellationToken ct)
    {
        var (_, answer, refused) = await TryAsync(call, null, ct);
        return refused is null ? answer! : throw refused;
    }

    /// <summary>Asks until GitHub answers or refuses.</summary>
    /// <typeparam name="T">The answer.</typeparam>
    /// <param name="call">The question.</param>
    /// <param name="stopBy">When to give up on a GitHub that cannot be reached.</param>
    /// <param name="ct">A signal.</param>
    public async Task<(bool Answered, T? Answer)> TryAskAsync<T>(
        Func<CancellationToken, Task<T>> call, DateTimeOffset stopBy, CancellationToken ct)
    {
        var (answered, answer, _) = await TryAsync(call, stopBy, ct);
        return (answered, answer);
    }

    private async Task<(bool Answered, T? Answer, GitHubException? Refused)> TryAsync<T>(
        Func<CancellationToken, Task<T>> call, DateTimeOffset? stopBy, CancellationToken ct)
    {
        T? answer = default;
        string? failing = null;
        GitHubException? refused = null;
        var tried = await RetryAsync(
            async token =>
            {
                try
                {
                    answer = await call(token);
                    if (failing is not null)
                        await SayAsync($"gh {failing} answers again");
                    return new Retried<Tried>(Tried.Done);
                }
                catch (GitHubException e)
                {
                    await ShowAsync(e.Error);
                    if (!e.Unreachable)
                    {
                        refused = e;
                        return new Retried<Tried>(Tried.Stopped);
                    }

                    failing = e.Command;
                    return new Again<Tried>($"gh {e.Command} failed", Tried.GaveUp);
                }
            },
            stopBy,
            ct);
        if (tried == Tried.GaveUp)
            await SayAsync($"gh {failing} still failing; giving up");
        return (tried == Tried.Done, answer, refused);
    }

    /// <summary>
    /// The one retry policy: tries <paramref name="attempt"/> again every poll while it says so, each reason said once,
    /// until <paramref name="stopBy"/> (never, when <c>null</c>), and returns how the last try ended.
    /// </summary>
    /// <typeparam name="T">How a try ends.</typeparam>
    /// <param name="attempt">One try.</param>
    /// <param name="stopBy">When to give up.</param>
    /// <param name="ct">A signal.</param>
    public async Task<T> RetryAsync<T>(Func<CancellationToken, Task<Retried<T>>> attempt, DateTimeOffset? stopBy, CancellationToken ct)
    {
        var announced = new HashSet<string>();
        while (true)
        {
            var outcome = await attempt(ct);
            if (outcome is not Again<T> again || clock.GetUtcNow() >= stopBy)
                return outcome.Ending;
            if (announced.Add(again.Reason))
                await SayAsync($"{again.Reason}; trying again every {poll.TotalSeconds}s");
            await Task.Delay(poll, clock, ct);
        }
    }

    private enum Tried
    {
        Done = 0,
        Stopped = 1,
        GaveUp = 2,
    }
}
