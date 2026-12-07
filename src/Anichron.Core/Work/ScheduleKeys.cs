using Anichron.Core.Domain;

namespace Anichron.Core.Work;

/// <summary>
/// The dedup key a periodic kind's schedule carries, from its payload: one per storage config for a kind whose
/// payload implements <see cref="IStorageConfigPayload{TSelf}"/>, one for the kind otherwise.
/// </summary>
public sealed class ScheduleKeys
{
    private readonly Dictionary<WorkKind, Func<Guid, string>> perConfig = WorkPayloads.In(typeof(IWorkPayload).Assembly)
        .Where(IsPerConfigPayload)
        .ToDictionary(WorkPayloads.KindOf, PerConfigKeyOf);

    private readonly Dictionary<WorkKind, string> single = WorkPayloads.In(typeof(IWorkPayload).Assembly)
        .Select(t => (Kind: WorkPayloads.KindOf(t), Key: SingleKeyOf(t)))
        .Where(k => k.Key is not null)
        .ToDictionary(k => k.Kind, k => k.Key!);

    /// <summary>Whether the kind has a schedule per storage config.</summary>
    /// <param name="kind">A periodic kind.</param>
    public bool IsPerConfig(WorkKind kind) => perConfig.ContainsKey(kind);

    /// <summary>The key of a per-config kind's schedule for one config.</summary>
    /// <param name="kind">A kind for which <see cref="IsPerConfig"/> holds.</param>
    /// <param name="storageConfigId">The config.</param>
    public string For(WorkKind kind, Guid storageConfigId) => perConfig[kind](storageConfigId);

    /// <summary>The key of a kind's one schedule.</summary>
    /// <param name="kind">A kind for which <see cref="IsPerConfig"/> does not hold.</param>
    public string For(WorkKind kind) => single[kind];

    private static bool IsPerConfigPayload(Type t)
        => t.GetInterfaces().Any(i =>
            i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IStorageConfigPayload<>));

    private static Func<Guid, string> PerConfigKeyOf(Type payloadType)
        => typeof(Payload)
            .GetMethod(nameof(Payload.KeyFor))!
            .MakeGenericMethod(payloadType)
            .CreateDelegate<Func<Guid, string>>();

    private static string? SingleKeyOf(Type payloadType)
        => payloadType.GetConstructor(Type.EmptyTypes) is null
            ? null
            : ((IWorkPayload)Activator.CreateInstance(payloadType)!).DedupKey;

    private static class Payload
    {
        public static string KeyFor<TPayload>(Guid storageConfigId)
            where TPayload : IStorageConfigPayload<TPayload>
            => TPayload.For(storageConfigId).DedupKey!;
    }
}
