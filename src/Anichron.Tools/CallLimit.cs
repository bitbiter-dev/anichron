namespace Anichron.Tools;

/// <summary>How long one call over the network may take.</summary>
/// <param name="Time">The time.</param>
/// <param name="Clock">Measures it.</param>
internal sealed record CallLimit(TimeSpan Time, TimeProvider Clock)
{
    /// <summary>The answer of <paramref name="call"/>, or of <paramref name="late"/> once the call was ended at the limit.</summary>
    /// <typeparam name="T">The answer.</typeparam>
    /// <param name="limit">The limit, or <c>null</c> for as long as it takes.</param>
    /// <param name="call">The call.</param>
    /// <param name="late">Takes why it was ended.</param>
    /// <param name="ct">A signal, which throws.</param>
    public static async Task<T> RunAsync<T>(CallLimit? limit, Func<CancellationToken, Task<T>> call, Func<string, T> late, CancellationToken ct)
    {
        if (limit is null)
            return await call(ct);

        using var ended = new CancellationTokenSource(limit.Time, limit.Clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(ct, ended.Token);
        try
        {
            return await call(either.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return late($"no answer within {limit.Time.TotalSeconds:0}s");
        }
    }
}
