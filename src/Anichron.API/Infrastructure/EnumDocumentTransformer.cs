using Anichron.API.Endpoints;
using Anichron.API.Endpoints.Admin;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using System.Text.Json.Nodes;

namespace Anichron.API.Infrastructure;

/// <summary>
/// Describes the DTO properties that send an enum's name, and the work items' group query bind, by that enum's names;
/// the queue-work request's kind by the queueable kinds only, and a route's enum segment by its slugs.
/// </summary>
/// <param name="queueable">The kinds an admin may queue.</param>
internal sealed class EnumDocumentTransformer(QueueableWork queueable) : IOpenApiDocumentTransformer
{
    public Task TransformAsync(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        Name<WorkKind>(document, nameof(WorkItemDto), "kind");
        Name<WorkKind>(document, nameof(WorkerItemDto), "kind");
        Name<WorkKind>(document, nameof(WorkerAbandonedDto), "kind");
        Name<WorkKind>(document, nameof(WorkScheduleDto), "kind");
        Name<ScheduleState>(document, nameof(WorkScheduleLineDto), "state");
        Name<WorkItemStatus>(document, nameof(WorkItemDto), "status");
        Schema(document, nameof(WorkItemGroup), Enum.GetValues<WorkItemGroup>());
        Name<PublishedMediaType>(document, nameof(AssetDto), "mediaType");
        Name<PublishedMediaType>(document, nameof(ListedAssetDto), "mediaType");
        Name<PublishedMediaType>(document, nameof(SoftDeletedAssetDto), "mediaType");
        Name<PublishedMediaType>(document, nameof(ShelfCoverDto), "mediaType");
        Name<SoftDeleteReason>(document, nameof(SoftDeletedAssetDto), "reason");
        Slug<LibraryList>(document, $"{ApiPaths.Base}/{ApiPaths.Library.Group}{ApiPaths.Library.Visit}", ApiPaths.Library.List);
        Name(document, nameof(QueueWorkRequest), "kind", "QueueableWorkKind",
            Enum.GetValues<WorkKind>().Where(queueable.Kinds.Contains));
        return Task.CompletedTask;
    }

    private static void Name<TEnum>(OpenApiDocument document, string dto, string property)
        where TEnum : struct, Enum
        => Name(document, dto, property, typeof(TEnum).Name, Enum.GetValues<TEnum>());

    private static void Name<TEnum>(OpenApiDocument document, string dto, string property, string schema, IEnumerable<TEnum> values)
        where TEnum : struct, Enum
    {
        Schema(document, schema, values);
        document.Components!.Schemas![dto].Properties![property] = new OpenApiSchemaReference(schema, document);
    }

    private static void Slug<TEnum>(OpenApiDocument document, string path, string parameter)
        where TEnum : struct, Enum
    {
        var schema = typeof(TEnum).Name;
        Schema(document, schema, EnumSlugs.Of<TEnum>().Keys);
        var named = document.Paths[path].Operations!.Values.SelectMany(operation => operation.Parameters!.OfType<OpenApiParameter>());
        foreach (var slugged in named.Where(p => p.Name == parameter))
            slugged.Schema = new OpenApiSchemaReference(schema, document);
    }

    private static void Schema<TEnum>(OpenApiDocument document, string schema, IEnumerable<TEnum> values)
        where TEnum : struct, Enum
        => Schema(document, schema, values.Select(value => value.ToString()));

    private static void Schema(OpenApiDocument document, string schema, IEnumerable<string> names)
        => document.Components!.Schemas![schema] = new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Enum = [.. names.Select(name => (JsonNode)name)],
        };
}
