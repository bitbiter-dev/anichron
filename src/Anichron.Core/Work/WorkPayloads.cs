using Anichron.Core.Domain;
using System.Reflection;

namespace Anichron.Core.Work;

public static class WorkPayloads
{
    public static IEnumerable<Type> In(Assembly assembly)
        => assembly.GetTypes().Where(t => t is { IsAbstract: false, IsInterface: false }
            && t.IsAssignableTo(typeof(IWorkPayload)));

    /// <summary>The payloads of the periodic kinds, those implementing <see cref="IPeriodicPayload"/>.</summary>
    /// <param name="assembly">The assembly declaring the payloads.</param>
    public static IEnumerable<Type> PeriodicIn(Assembly assembly)
        => In(assembly).Where(t => t.IsAssignableTo(typeof(IPeriodicPayload)));

    /// <summary>Whether the payload's kind runs once per storage config, as an <see cref="IStorageConfigPayload{TSelf}"/>.</summary>
    /// <param name="payloadType">A payload type.</param>
    public static bool IsPerConfig(Type payloadType)
        => payloadType.GetInterfaces().Any(i =>
            i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IStorageConfigPayload<>));

    public static WorkKind KindOf(Type payloadType)
        => (WorkKind)typeof(PayloadStatics)
            .GetMethod(nameof(PayloadStatics.Kind))!
            .MakeGenericMethod(payloadType)
            .Invoke(null, null)!;

    /// <summary>The interval a periodic kind's seeded row starts with.</summary>
    /// <param name="payloadType">A payload implementing <see cref="IPeriodicPayload"/>.</param>
    public static int DefaultIntervalHoursOf(Type payloadType)
        => (int)typeof(PayloadStatics)
            .GetMethod(nameof(PayloadStatics.DefaultHours))!
            .MakeGenericMethod(payloadType)
            .Invoke(null, null)!;

    private static class PayloadStatics
    {
        public static WorkKind Kind<TPayload>()
            where TPayload : IWorkPayload
            => TPayload.Kind;

        public static int DefaultHours<TPayload>()
            where TPayload : IPeriodicPayload
            => TPayload.DefaultIntervalHours;
    }
}
