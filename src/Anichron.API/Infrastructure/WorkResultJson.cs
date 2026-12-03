using Anichron.Core.Work;
using System.Text.Json.Serialization.Metadata;

namespace Anichron.API.Infrastructure;

/// <summary>Sends a <see cref="WorkResult"/> as its kind's result, with the kind as <c>kind</c>.</summary>
internal static class WorkResultJson
{
    internal const string Discriminator = "kind";

    public static void Describe(JsonTypeInfo info)
    {
        if (info.Type != typeof(WorkResult))
            return;

        info.PolymorphismOptions = new JsonPolymorphismOptions { TypeDiscriminatorPropertyName = Discriminator };
        foreach (var (kind, type) in WorkResults.ByKind())
            info.PolymorphismOptions.DerivedTypes.Add(new JsonDerivedType(type, kind.ToString()));
    }
}
