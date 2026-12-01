using Anichron.Core.Work;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Anichron.API.Infrastructure;

/// <summary>Marks every field of each kind's result as sent, its <c>kind</c> included, as the API's JSON always writes them.</summary>
internal sealed class WorkResultDocumentTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        foreach (var variant in document.Components!.Schemas![nameof(WorkResult)].AnyOf!.Cast<OpenApiSchemaReference>())
        {
            var schema = (OpenApiSchema)document.Components.Schemas[variant.Reference.Id!];
            schema.Required = new HashSet<string>(schema.Properties!.Keys, StringComparer.Ordinal);
        }

        return Task.CompletedTask;
    }
}
