using Anichron.API.Endpoints;
using Anichron.Core.Domain;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using System.Globalization;

namespace Anichron.API.Infrastructure;

/// <summary>Publishes <see cref="Glass"/>'s limits and steps on <see cref="GlassValue"/>, which no attribute can carry for a decimal.</summary>
internal sealed class GlassDocumentTransformer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        var properties = document.Components!.Schemas![nameof(GlassValue)].Properties!;
        Bound(properties["blur"], Glass.MinBlur, Glass.MaxBlur, Glass.BlurStep);
        Bound(properties["opacity"], Glass.MinOpacity, Glass.MaxOpacity, Glass.OpacityStep);
        return Task.CompletedTask;
    }

    private static void Bound(IOpenApiSchema property, decimal minimum, decimal maximum, decimal step)
    {
        var schema = (OpenApiSchema)property;
        schema.Minimum = minimum.ToString(CultureInfo.InvariantCulture);
        schema.Maximum = maximum.ToString(CultureInfo.InvariantCulture);
        schema.MultipleOf = step;
    }
}
