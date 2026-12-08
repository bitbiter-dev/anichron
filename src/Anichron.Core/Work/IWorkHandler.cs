namespace Anichron.Core.Work;

/// <summary>
/// Runs one kind of work item. Delivery is at least once: each run starts from scratch and
/// converges, and its side effects are safe to repeat. The returned result, if any, becomes the
/// item's result; null records none, as when the item's storage config is missing or disabled.
/// </summary>
/// <typeparam name="TPayload">The payload of the kind this handler runs.</typeparam>
/// <typeparam name="TResult">The result the payload declares.</typeparam>
public interface IWorkHandler<in TPayload, TResult>
    where TPayload : IWorkPayload<TResult>
    where TResult : WorkResult
{
    Task<TResult?> RunAsync(TPayload payload, WorkRun run, CancellationToken ct);
}

/// <summary>The run of one claimed item, as its handler sees it.</summary>
/// <param name="ItemId">The work item being run.</param>
/// <param name="Progress">Where the handler reports its progress.</param>
public sealed record WorkRun(Guid ItemId, IWorkProgress Progress);
