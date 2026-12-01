using Anichron.Core.Domain;
using System.Reflection;

namespace Anichron.Core.Work;

public static class WorkPayloads
{
    public static IEnumerable<Type> In(Assembly assembly)
        => assembly.GetTypes().Where(t => t is { IsAbstract: false, IsInterface: false }
            && t.IsAssignableTo(typeof(IWorkPayload)));

    public static WorkKind KindOf(Type payloadType)
        => (WorkKind)typeof(PayloadKind)
            .GetMethod(nameof(PayloadKind.Of))!
            .MakeGenericMethod(payloadType)
            .Invoke(null, null)!;

    private static class PayloadKind
    {
        public static WorkKind Of<TPayload>()
            where TPayload : IWorkPayload
            => TPayload.Kind;
    }
}

/// <summary>Each kind's result type, as its payload declares it through <see cref="IWorkPayload{TResult}"/>.</summary>
public static class WorkResults
{
    public static IReadOnlyDictionary<WorkKind, Type> ByKind() => In(typeof(IWorkPayload).Assembly);

    internal static IReadOnlyDictionary<WorkKind, Type> In(Assembly assembly)
        => WorkPayloads.In(assembly)
            .SelectMany(payload => payload.GetInterfaces()
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IWorkPayload<>))
                .Select(i => (Kind: WorkPayloads.KindOf(payload), Result: i.GetGenericArguments()[0])))
            .ToDictionary(pair => pair.Kind, pair => pair.Result);
}
