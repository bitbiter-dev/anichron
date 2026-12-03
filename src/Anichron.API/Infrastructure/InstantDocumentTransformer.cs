using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Anichron.API.Infrastructure;

/// <summary>Describes an <see cref="Instant"/> as the ISO string the API's JSON sends.</summary>
internal sealed class InstantDocumentTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        document.Components!.Schemas![nameof(Instant)] = new OpenApiSchema { Type = JsonSchemaType.String, Format = "date-time" };
        return Task.CompletedTask;
    }
}
