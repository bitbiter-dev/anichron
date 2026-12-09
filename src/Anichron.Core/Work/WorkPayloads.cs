using Anichron.Core.Domain;
using System.Reflection;

namespace Anichron.Core.Work;

public static class WorkPayloads
{
    public static IEnumerable<Type> In(Assembly assembly)
        => assembly.GetTypes().Where(t => t is { IsAbstract: false, IsInterface: false }
            && t.IsAssignableTo(typeof(IWorkPayload)));

    public static IEnumerable<Type> PeriodicIn(Assembly assembly)
        => In(assembly).Where(t => t.IsAssignableTo(typeof(IPeriodicPayload)));

    /// <summary>Each periodic kind, as declared by the payloads implementing <see cref="IPeriodicPayload"/>.</summary>
    public static IReadOnlyList<WorkKind> PeriodicKinds() => [.. PeriodicIn(typeof(IWorkPayload).Assembly).Select(KindOf)];

    /// <summary>Each periodic kind with the interval its stored row starts with.</summary>
    public static IReadOnlyList<(WorkKind Kind, int Hours)> DefaultIntervals()
        => [.. PeriodicIn(typeof(IWorkPayload).Assembly).Select(t => (KindOf(t), DefaultIntervalHoursOf(t)))];

    /// <summary>A payload whose kind has one schedule, not one per storage config.</summary>
    /// <param name="payloadType">A periodic payload for which <see cref="IsPerConfig"/> does not hold.</param>
    public static IWorkPayload SingleOf(Type payloadType) => (IWorkPayload)Activator.CreateInstance(payloadType)!;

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
