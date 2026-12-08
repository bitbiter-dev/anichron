using Anichron.Core.Domain;

namespace Anichron.Core.Work;

/// <summary>The per-config kinds an admin may queue: those whose payload implements <see cref="IQueueablePayload{TSelf}"/>.</summary>
public sealed class QueueableWork
{
    private delegate Task<Enqueued?> Enqueue(IWorkQueue queue, Guid storageConfigId, Guid requestedBy, CancellationToken ct);

    private readonly Dictionary<WorkKind, Enqueue> enqueue = WorkPayloads.In(typeof(IWorkPayload).Assembly)
        .Where(IsQueueable)
        .ToDictionary(WorkPayloads.KindOf, EnqueueOf);

    public IReadOnlyCollection<WorkKind> Kinds => enqueue.Keys;

    /// <summary>Queues <paramref name="kind"/> for the config.</summary>
    /// <param name="queue">The queue to write to.</param>
    /// <param name="kind">One of <see cref="Kinds"/>.</param>
    /// <param name="storageConfigId">The config the work is for.</param>
    /// <param name="requestedBy">The admin who queues it.</param>
    /// <param name="ct">Cancels the write.</param>
    /// <returns>The queued item, or null when the config is disabled or gone.</returns>
    public Task<Enqueued?> EnqueueAsync(
        IWorkQueue queue, WorkKind kind, Guid storageConfigId, Guid requestedBy, CancellationToken ct)
        => enqueue[kind](queue, storageConfigId, requestedBy, ct);

    private static bool IsQueueable(Type t)
        => t.GetInterfaces().Any(i =>
            i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IQueueablePayload<>));

    private static Enqueue EnqueueOf(Type payloadType)
        => typeof(Payload)
            .GetMethod(nameof(Payload.EnqueueAsync))!
            .MakeGenericMethod(payloadType)
            .CreateDelegate<Enqueue>();

    private static class Payload
    {
        public static Task<Enqueued?> EnqueueAsync<TPayload>(
            IWorkQueue queue, Guid storageConfigId, Guid requestedBy, CancellationToken ct)
            where TPayload : IQueueablePayload<TPayload>
            => queue.EnqueueAsync(TPayload.For(storageConfigId), requestedBy, ct);
    }
}
