using Anichron.Core.Domain;
using Anichron.Core.Work;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Anichron.API.Infrastructure;

/// <summary>Rejects integers for <see cref="WorkKind"/>; names it by its C# member name.</summary>
public sealed class NamedWorkKindConverter() : JsonStringEnumConverter<WorkKind>(null, allowIntegerValues: false);

/// <summary>Gives the queue-work request's kind field its own schema listing only the requestable kinds.</summary>
internal sealed class QueueableWorkKindDocumentTransformer : IOpenApiDocumentTransformer
{
    private const string schemaName = "QueueableWorkKind";
    private const string dtoName = "QueueWorkRequest";
    private const string propertyName = "kind";

    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        var schemas = document.Components!.Schemas!;
        schemas[schemaName] = new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Enum = [.. RequestableWork.Kinds()
                .OrderBy(k => (int)k)
                .Select(k => (JsonNode)k.ToString())],
        };
        if (schemas.TryGetValue(dtoName, out var dto))
            dto.Properties![propertyName] = new OpenApiSchemaReference(schemaName, document);
        return Task.CompletedTask;
    }
}
