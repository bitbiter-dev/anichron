using Anichron.Core.Domain;
using NodaTime.Serialization.SystemTextJson;
using System.Text.Json;

namespace Anichron.Core.Work;

public static class WorkJson
{
    public static JsonSerializerOptions Options
        => new JsonSerializerOptions(JsonSerializerDefaults.Web).ConfigureForNodaTime(DateTimeZoneProviders.Tzdb);

    public static string Serialize<TPayload>(TPayload payload)
        where TPayload : IWorkPayload
        => JsonSerializer.Serialize(payload, Options);

    public static TPayload Deserialize<TPayload>(string json)
        where TPayload : IWorkPayload
        => JsonSerializer.Deserialize<TPayload>(json, Options)
            ?? throw new JsonException($"The payload of a {TPayload.Kind} item is null.");

    public static string? SerializeResult(WorkResult? result)
        => result is null ? null : JsonSerializer.Serialize(result, result.GetType(), Options);

    /// <summary>A stored result, read as the type its kind's payload declares.</summary>
    /// <param name="kind">The item's kind.</param>
    /// <param name="json">The stored result.</param>
    /// <returns>The result.</returns>
    /// <exception cref="JsonException">The stored result is <c>null</c> or not the kind's result.</exception>
    public static WorkResult DeserializeResult(WorkKind kind, string json)
        => (WorkResult?)JsonSerializer.Deserialize(json, WorkResults.ByKind()[kind], Options)
            ?? throw new JsonException($"The result of a {kind} item is null.");
}
