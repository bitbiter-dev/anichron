using Anichron.API.Infrastructure;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Anichron.API.Endpoints;

/// <summary>A list's first asset as a cover.</summary>
/// <param name="Id">The asset.</param>
/// <param name="MediaType">What the asset plays as.</param>
/// <param name="Thumbnail">The thumbnail's URL, or <c>null</c> when it has none yet.</param>
/// <param name="Blurhash">The asset's placeholder.</param>
public sealed record ShelfCoverDto(Guid Id, string MediaType, string? Thumbnail, string? Blurhash);

/// <summary>One list of the library.</summary>
/// <param name="Total">The count of the whole list.</param>
/// <param name="Covers">The list's first assets, in its order.</param>
/// <param name="New">Whether something arrived in the list since the caller last opened it.</param>
public sealed record ShelfDto(
    int Total,
    [property: MaxLength(ILibraryReader.MostCovers)] IReadOnlyList<ShelfCoverDto> Covers,
    bool New);

public sealed record LibraryDto(ShelfDto Hidden, ShelfDto Removed, ShelfDto Undated);

public static class LibraryEndpoints
{
    public static IEndpointRouteBuilder MapLibraryEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiPaths.Library.Group).WithTags("Library").RequireUser();
        group.MapGet(string.Empty, GetLibraryAsync)
             .Produces<LibraryDto>();
        group.MapPut(ApiPaths.Library.Visit, MarkVisitedAsync)
             .Produces(StatusCodes.Status204NoContent)
             .Produces(StatusCodes.Status404NotFound)
             .AddOpenApiOperationTransformer(DescribeListAsync);
        return app;
    }

    internal static async Task<IResult> GetLibraryAsync(
        ClaimsPrincipal user,
        [FromServices] ILibraryReader reader,
        CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Results.Unauthorized();

        var library = await reader.ReadAsync(userId, ct);
        return Results.Ok(new LibraryDto(ToDto(library.Hidden), ToDto(library.Removed), ToDto(library.Undated)));
    }

    internal static async Task<IResult> MarkVisitedAsync(
        string list,
        ClaimsPrincipal user,
        [FromServices] ILibraryVisitWriter writer,
        CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Results.Unauthorized();
        if (ListOf(list) is not { } visited)
            return Results.NotFound();

        await writer.MarkVisitedAsync(userId, visited, ct);
        return Results.NoContent();
    }

    private static Dictionary<string, LibraryList> Lists
        => Enum.GetValues<LibraryList>().ToDictionary(list => JsonNamingPolicy.KebabCaseLower.ConvertName(list.ToString()));

    private static LibraryList? ListOf(string slug)
        => Lists.TryGetValue(slug, out var list) ? list : null;

    private static Task DescribeListAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        var schemas = context.Document!.Components!.Schemas!;
        schemas[nameof(LibraryList)] = new OpenApiSchema
        {
            Type = JsonSchemaType.String,
            Enum = [.. Lists.Keys.Select(slug => (JsonNode)slug)],
        };
        foreach (var list in operation.Parameters!.OfType<OpenApiParameter>().Where(parameter => parameter.Name == "list"))
            list.Schema = new OpenApiSchemaReference(nameof(LibraryList), context.Document);

        return Task.CompletedTask;
    }

    private static ShelfDto ToDto(Shelf shelf)
        => new(shelf.Total, [.. shelf.Covers.Select(AssetDtoMapper.ToCoverDto)], shelf.New);
}
