using Anichron.Core.Domain;
using System.Reflection;

namespace Anichron.Core.Work;

public static class RequestableWork
{
    public static IReadOnlySet<WorkKind> Kinds() => KindsIn(typeof(IWorkPayload).Assembly);

    internal static IReadOnlySet<WorkKind> KindsIn(Assembly assembly)
        => WorkPayloads.In(assembly)
            .Where(t => t.GetInterfaces().Any(i =>
                i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequestablePayload<>)))
            .Select(WorkPayloads.KindOf)
            .ToHashSet();

    public static Task<Enqueued> EnqueueAsync(
        IWorkQueue queue, WorkKind kind, Guid storageConfigId, Guid requestedBy, CancellationToken ct)
        => EnqueueInAsync(queue, kind, storageConfigId, requestedBy, typeof(IWorkPayload).Assembly, ct);

    internal static Task<Enqueued> EnqueueInAsync(
        IWorkQueue queue, WorkKind kind, Guid storageConfigId, Guid requestedBy, Assembly assembly, CancellationToken ct)
    {
        var payloadType = WorkPayloads.In(assembly)
            .First(t => t.GetInterfaces().Any(i =>
                i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IRequestablePayload<>))
                && WorkPayloads.KindOf(t) == kind);
        return (Task<Enqueued>)typeof(RequestableWork)
            .GetMethod(nameof(EnqueuePayloadAsync), BindingFlags.Static | BindingFlags.Public)!
            .MakeGenericMethod(payloadType)
            .Invoke(null, [queue, storageConfigId, requestedBy, ct])!;
    }

    public static Task<Enqueued> EnqueuePayloadAsync<TPayload>(
        IWorkQueue queue, Guid storageConfigId, Guid requestedBy, CancellationToken ct)
        where TPayload : IRequestablePayload<TPayload>
        => queue.EnqueueAsync(TPayload.For(storageConfigId), requestedBy, ct);
}
