using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using System.Text.Json.Nodes;

namespace Anichron.API.Infrastructure;

/// <summary>Describes the <c>code</c> extension that the API's own problems carry, and each field error, as an <c>ErrorCode</c>.</summary>
internal sealed class ProblemCodeDocumentTransformer : IOpenApiDocumentTransformer
{
    private const string errorCodeSchema = "ErrorCode";
    private const string errorsProperty = "errors";

    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        var schemas = document.Components!.Schemas!;
        document.AddComponent(errorCodeSchema, ErrorCode());
        foreach (var name in ProblemSchemas(document))
        {
            var properties = schemas[name].Properties!;
            properties[ApiProblems.CodeExtension] = new OpenApiSchemaReference(errorCodeSchema, document);
            if (properties.ContainsKey(errorsProperty))
                properties[errorsProperty] = FieldErrors(document);
        }

        return Task.CompletedTask;
    }

    private static HashSet<string> ProblemSchemas(OpenApiDocument document)
        => [.. document.Paths
            .SelectMany(path => path.Value.Operations!.Values)
            .SelectMany(operation => operation.Responses!.Values)
            .SelectMany(response => response.Content ?? new Dictionary<string, IOpenApiMediaType>())
            .Where(media => media.Key == EndpointResponses.ProblemContentType)
            .Select(media => media.Value.Schema)
            .OfType<OpenApiSchemaReference>()
            .Select(schema => schema.Reference.Id)
            .OfType<string>()];

    private static OpenApiSchema FieldErrors(OpenApiDocument document)
        => new()
        {
            Type = JsonSchemaType.Object,
            AdditionalProperties = new OpenApiSchema
            {
                Type = JsonSchemaType.Array,
                Items = new OpenApiSchemaReference(errorCodeSchema, document),
            },
        };

    private static OpenApiSchema ErrorCode()
        => new()
        {
            Type = JsonSchemaType.String,
            Enum = [.. ErrorCodes.All().Select(code => (JsonNode)code)],
        };
}
