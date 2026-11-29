using Anichron.API.Infrastructure;
using Anichron.Core.Data.Repository;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;
using NodaTime.Text;
using System.Globalization;
using System.Security.Claims;

namespace Anichron.API.Endpoints;

public sealed record FlashbackYearDto(int Year, IReadOnlyList<AssetDto> Assets);

public sealed record OnThisDayDto(string Date, IReadOnlyList<FlashbackYearDto> Years);

public sealed record RecentDayDto(string Date, int Year, AssetDto Memory);

public sealed record RecentDaysDto(IReadOnlyList<RecentDayDto> Days);

public static class FlashbackEndpoints
{
    private const int fewestDays = 1;
    private const int mostDays = IFlashbackReader.MostRecentDays;

    public static IEndpointRouteBuilder MapFlashbackEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup(ApiPaths.Flashbacks.Group).WithTags("Flashbacks").RequireUser();
        group.MapGet(ApiPaths.Flashbacks.OnThisDay, GetOnThisDayAsync)
             .Produces<OnThisDayDto>()
             .ProducesValidationProblem();
        group.MapGet(ApiPaths.Flashbacks.Days, GetRecentDaysAsync)
             .Produces<RecentDaysDto>()
             .ProducesValidationProblem()
             .AddOpenApiOperationTransformer(DescribeLimitAsync);
        return app;
    }

    internal static async Task<IResult> GetOnThisDayAsync(
        string? date,
        ClaimsPrincipal user,
        [FromServices] IFlashbackReader reader,
        [FromServices] IClock clock,
        [FromServices] DateTimeZone zone,
        CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Results.Unauthorized();

        LocalDate day;
        if (date is null)
            day = clock.GetCurrentInstant().InZone(zone).Date;
        else if (LocalDatePattern.Iso.Parse(date) is { Success: true } parsed)
            day = parsed.Value;
        else
            return InvalidDate(nameof(date));

        var years = await reader.ReadDayAsync(userId, day, ct);
        return Results.Ok(new OnThisDayDto(
            LocalDatePattern.Iso.Format(day),
            [.. years.Select(year => new FlashbackYearDto(year.Year, [.. year.Memories.Select(AssetDtoMapper.ToDto)]))]));
    }

    private static Task DescribeLimitAsync(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        foreach (var limit in operation.Parameters!.OfType<OpenApiParameter>().Where(parameter => parameter.Name == "limit"))
        {
            limit.Schema = new OpenApiSchema
            {
                Type = JsonSchemaType.Integer,
                Minimum = fewestDays.ToString(CultureInfo.InvariantCulture),
                Maximum = mostDays.ToString(CultureInfo.InvariantCulture),
            };
        }

        return Task.CompletedTask;
    }

    internal static async Task<IResult> GetRecentDaysAsync(
        string? before,
        string? since,
        string? limit,
        ClaimsPrincipal user,
        [FromServices] IFlashbackReader reader,
        CancellationToken ct)
    {
        if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Results.Unauthorized();
        if (Date(before) is not { Success: true } end)
            return InvalidDate(nameof(before));
        var start = Date(since);
        if (start is { Success: false })
            return InvalidDate(nameof(since));
        if (!int.TryParse(limit, NumberStyles.None, CultureInfo.InvariantCulture, out var most) || most is < fewestDays or > mostDays)
        {
            return ApiProblems.FieldProblem(
                StatusCodes.Status400BadRequest,
                ErrorCodes.InvalidLimit,
                nameof(limit),
                $"limit must be a whole number from {fewestDays} to {mostDays}.");
        }

        var days = await reader.ReadRecentDaysAsync(userId, end.Value, start?.Value, most, ct);
        return Results.Ok(new RecentDaysDto(
            [.. days.Select(day => new RecentDayDto(LocalDatePattern.Iso.Format(day.Date), day.Year, AssetDtoMapper.ToDto(day.Memory)))]));
    }

    private static ParseResult<LocalDate>? Date(string? text)
        => text is null ? null : LocalDatePattern.Iso.Parse(text);

    private static IResult InvalidDate(string field)
        => ApiProblems.FieldProblem(
            StatusCodes.Status400BadRequest,
            ErrorCodes.InvalidDate,
            field,
            $"{field} must be a calendar date in the form YYYY-MM-DD.");
}
