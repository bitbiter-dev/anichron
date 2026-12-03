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
