using Anichron.OpenApiGenerator;
using Microsoft.OpenApi;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.API.Tests.Unit.Infrastructure;

public sealed partial class ApiDocumentTests(RouteTableTests.RouteTable table, ApiDocumentTests.Document composed)
    : IClassFixture<RouteTableTests.RouteTable>, IClassFixture<ApiDocumentTests.Document>
{
    public sealed class Document : IAsyncLifetime
    {
        internal OpenApiDocument Value { get; private set; } = null!;

        public async ValueTask InitializeAsync() => Value = await ApiDocument.ComposeAsync();

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    [GeneratedRegex(@"\{(\w+):[^}]+\}")]
    private static partial Regex RouteConstraint();

    private const string Problem = "application/problem+json ProblemDetails";
    private const string Invalid = "application/problem+json HttpValidationProblemDetails";
    private const string SignIn = "application/problem+json SignInProblemDetails";
    private const string SignInInvalid = "application/problem+json SignInValidationProblemDetails";

    private static readonly string[] User = [$"401 {Problem}"];
    private static readonly string[] Body = [$"400 {Problem}", $"413 {Problem}", $"415 {Problem}"];
    private static readonly string[] RateLimited = [$"429 {Problem}"];
    private static readonly string[] Everywhere = [$"403 {Problem}", $"503 {Problem}"];

    private static string[] Of(params IEnumerable<string>[] parts) => [.. parts.SelectMany(part => part)];

    public static TheoryData<string, string[]> Responses => new()
    {
        { "POST /api/v1/auth/register", Of(["200 application/json SessionResponse", $"409 {Invalid}", $"422 {Invalid}"], Body, RateLimited) },
        { "POST /api/v1/auth/login", Of(["200 application/json SessionResponse", $"401 {SignIn}"], Body, RateLimited) },
        { "POST /api/v1/auth/login/mobile", Of(["200 application/json SessionResponse", $"401 {SignIn}"], Body, RateLimited) },
        { "POST /api/v1/auth/refresh", Of(["200 application/json SessionResponse", $"401 {Problem}"], Body, RateLimited) },
        { "POST /api/v1/auth/logout", Of(["204", $"401 {Problem}"], Body) },
        { "GET /api/v1/users/me", ["200 application/json UserProfileResponse", $"401 {Problem}", $"404 {Problem}"] },
        { "POST /api/v1/users/me/password", ["200 application/json SessionResponse", $"400 {SignInInvalid}", $"401 {Problem}", $"413 {Problem}", $"415 {Problem}", $"422 {Invalid}", $"429 {Problem}"] },
        { "PUT /api/v1/users/me/language", Of(["204", $"400 {Invalid}", $"404 {Problem}", $"413 {Problem}", $"415 {Problem}"], User) },
        { "PUT /api/v1/users/me/opening", Of(["204", $"404 {Problem}"], User, Body) },
        { "PUT /api/v1/users/me/reactions", Of(["204", $"404 {Problem}"], User, Body) },
        { "PUT /api/v1/users/me/year-change", Of(["204", $"404 {Problem}"], User, Body) },
        { "PUT /api/v1/users/me/glass", Of(["204", $"400 {Invalid}", $"404 {Problem}", $"413 {Problem}", $"415 {Problem}"], User) },
        { "POST /api/v1/users", Of(["201 application/json AdminCreatedUserResponse", $"409 {Invalid}", $"422 {Invalid}"], User, Body, RateLimited) },
        { "GET /api/v1/users", Of(["200 application/json AdminUserResponse[]"], User) },
        { "GET /api/v1/users/{userId}", Of(["200 application/json AdminUserDetailResponse", $"404 {Problem}"], User) },
        { "PATCH /api/v1/users/{userId}", Of(["200 application/json AdminUserResponse", $"404 {Problem}"], User, Body, RateLimited) },
        { "DELETE /api/v1/users/{userId}", Of(["204", $"404 {Problem}", $"409 {Problem}"], User, RateLimited) },
        { "POST /api/v1/users/{userId}/password-reset", Of(["200 application/json AdminPasswordResetResponse", $"404 {Problem}"], User, RateLimited) },
        { "GET /api/v1/proxies/{assetId}/{type}", Of(["200 image/jpeg Stream", "200 image/jxl Stream", "200 video/mp4 Stream", "206 image/jpeg Stream", "206 image/jxl Stream", "206 video/mp4 Stream", "304", $"404 {Problem}", $"412 {Problem}", "416"], User) },
        { "PATCH /api/v1/assets/{assetId}/interaction", Of(["200 application/json AssetInteractionDto", $"404 {Problem}"], User, Body) },
        { "PATCH /api/v1/assets/interactions", Of(["200 application/json InteractionsAppliedDto", $"400 {Invalid}", $"413 {Problem}", $"415 {Problem}"], User) },
        { "GET /api/v1/assets/hidden", Of(["200 application/json HiddenAssetsPageDto", $"400 {Invalid}"], User) },
        { "GET /api/v1/assets/undated", Of(["200 application/json UndatedAssetsPageDto", $"400 {Invalid}"], User) },
        { "GET /api/v1/assets/soft-deleted", Of(["200 application/json SoftDeletedAssetsPageDto", $"400 {Invalid}"], User) },
        { "POST /api/v1/assets/purges", Of(["202 application/json PurgeAcceptedDto", $"400 {Invalid}", $"413 {Problem}", $"415 {Problem}"], User, RateLimited) },
        { "GET /api/v1/flashbacks/on-this-day", Of(["200 application/json OnThisDayDto", $"400 {Invalid}"], User) },
        { "GET /api/v1/flashbacks/days", Of(["200 application/json RecentDaysDto", $"400 {Invalid}"], User) },
        { "PUT /api/v1/flashbacks/days/{date}/seen", Of(["204", $"400 {Invalid}"], User) },
        { "GET /api/v1/library", Of(["200 application/json LibraryDto"], User) },
        { "PUT /api/v1/library/{list}/visit", Of(["204", $"404 {Problem}"], User) },
        { "GET /api/v1/bursts/{burstId}/assets", Of(["200 application/json AssetDto[]", $"404 {Problem}"], User) },
        { "GET /api/v1/admin/work-items", Of(["200 application/json WorkItemPageDto", $"400 {Invalid}"], User) },
        { "GET /api/v1/admin/work-items/events", Of(["200 text/event-stream WorkItemDto items"], User) },
        { "GET /api/v1/admin/work-items/counts", Of(["200 application/json WorkItemCountsDto"], User) },
        { "GET /api/v1/admin/work-items/{workItemId}", Of(["200 application/json WorkItemDto", $"404 {Problem}"], User) },
        { "POST /api/v1/admin/work-items/{workItemId}/cancel", Of(["200 application/json WorkItemDto", "202 application/json WorkItemDto", $"404 {Problem}", "409 application/json WorkItemDto"], User) },
        { "GET /api/v1/admin/storage-configs", Of(["200 application/json StorageConfigDto[]", $"404 {Problem}"], User) },
        { "POST /api/v1/admin/storage-configs", Of(["201 application/json StorageConfigDto", $"404 {Problem}", $"409 {Invalid}", $"422 {Invalid}"], User, Body) },
        { "POST /api/v1/admin/storage-configs/{configId}/disable", Of(["200 application/json StorageConfigDto", $"404 {Problem}", $"409 {Problem}"], User) },
        { "POST /api/v1/admin/storage-configs/{configId}/enable", Of(["200 application/json StorageConfigDto", $"404 {Problem}", $"409 {Problem}"], User) },
        { "DELETE /api/v1/admin/storage-configs/{configId}", Of(["204", "202 application/json StorageConfigDto", $"404 {Problem}", $"409 {Problem}"], User) },
        { "GET /api/v1/admin/workers", Of(["200 application/json WorkerDto[]"], User) },
        { "GET /api/v1/admin/work-schedules", Of(["200 application/json WorkScheduleDto[]"], User) },
        { "PUT /api/v1/admin/work-schedules/{kind}", Of(["200 application/json WorkScheduleDto", $"400 {Invalid}", $"404 {Problem}", $"413 {Problem}", $"415 {Problem}"], User) },
        { "POST /api/v1/admin/work-items", Of(["200 application/json WorkItemDto", "201 application/json WorkItemDto", $"404 {Problem}", $"400 {Invalid}", $"413 {Problem}", $"415 {Problem}"], User) },
        { "POST /api/v1/admin/proxy-sweeps", Of(["202 application/json ProxySweepRequestedDto"], User) },
        { "GET /api/v1/admin/proxy-sweeps/{sweepId}/orphans", Of(["200 application/json ProxyOrphanPageDto", $"400 {Invalid}", $"404 {Problem}", $"409 {Problem}"], User) },
        { "POST /api/v1/admin/proxy-sweeps/{sweepId}/deletions", Of(["202 application/json ProxyDeletionsRequestedDto", $"400 {Invalid}", $"404 {Problem}", $"409 {Problem}", $"413 {Problem}", $"415 {Problem}"], User) },
    };

    [Theory]
    [MemberData(nameof(Responses))]
    public void Operation_DescribesEveryResponseItCanGive(string operation, string[] expected)
    {
        var (method, path) = (operation.Split(' ')[0], operation.Split(' ')[1]);
        var described = composed.Value.Paths[path].Operations![new HttpMethod(method)].Responses!
            .SelectMany(response => response.Value.Content is { Count: > 0 } content
                ? content.Select(media => $"{response.Key} {media.Key} {Described(media.Value)}".TrimEnd())
                : [response.Key]);

        described.Should().BeEquivalentTo([.. expected, .. Everywhere]);
    }

    [Fact]
    public void Responses_CoverEveryOperation()
        => Responses.Select(row => row.Data.Item1).Should().HaveCount(OperationCount());

    [Fact]
    public void ProblemSchemas_CarryTheErrorCode()
    {
        foreach (var name in new[] { "ProblemDetails", "HttpValidationProblemDetails", "SignInProblemDetails", "SignInValidationProblemDetails" })
        {
            var properties = composed.Value.Components!.Schemas![name].Properties!;
            properties.Should().ContainKey("code").WhoseValue.Should().BeOfType<OpenApiSchemaReference>()
                .Which.Reference.Id.Should().Be("ErrorCode");
            properties.Should().ContainKey("detail");
        }
    }

    [Fact]
    public void OnlyProblemSchemas_CarryTheErrorCode()
        => composed.Value.Components!.Schemas!
            .Where(schema => schema.Value.Properties?.ContainsKey("code") == true)
            .Select(schema => schema.Key)
            .Should().BeEquivalentTo("ProblemDetails", "HttpValidationProblemDetails", "SignInProblemDetails", "SignInValidationProblemDetails");

    [Fact]
    public void OnlyValidationProblemSchemas_ListFieldErrors()
        => composed.Value.Components!.Schemas!
            .Where(schema => schema.Value.Properties?.ContainsKey("errors") == true)
            .Select(schema => schema.Key)
            .Should().BeEquivalentTo("HttpValidationProblemDetails", "SignInValidationProblemDetails");

    [Theory]
    [InlineData("SignInProblemDetails")]
    [InlineData("SignInValidationProblemDetails")]
    public void SignInProblem_MayCarryTheTriesLeft(string name)
        => composed.Value.Components!.Schemas![name].Properties!
            .Should().ContainKey("triesLeft").WhoseValue.Type.Should().Be(JsonSchemaType.Integer | JsonSchemaType.Null);

    [Theory]
    [InlineData("HttpValidationProblemDetails")]
    [InlineData("SignInValidationProblemDetails")]
    public void FieldErrors_AreErrorCodes(string name)
    {
        var errors = composed.Value.Components!.Schemas![name].Properties!["errors"];

        SchemaName(errors.AdditionalProperties).Should().Be("ErrorCode[]");
    }

    [Fact]
    public void ErrorCode_ListsEveryCodeTheApiGives()
    {
        var errorCode = composed.Value.Components!.Schemas!["ErrorCode"];

        errorCode.Type.Should().Be(JsonSchemaType.String);
        errorCode.Enum!.Select(value => value.GetValue<string>()).Should().Equal(
            "account_disabled",
            "cannot_modify_self",
            "credential_too_long",
            "cross_site_request",
            "email_taken",
            "invalid_asset_count",
            "invalid_credentials",
            "invalid_cursor",
            "invalid_date",
            "invalid_email",
            "invalid_glass",
            "invalid_language",
            "invalid_limit",
            "invalid_orphan_count",
            "invalid_page",
            "invalid_page_size",
            "invalid_schedule_interval",
            "invalid_username",
            "invite_token_invalid",
            "kind_not_queueable",
            "orphan_ids_or_all",
            "password_change_required",
            "password_pwned",
            "password_too_long",
            "password_too_short",
            "password_unchanged",
            "path_already_assigned",
            "path_invalid",
            "path_overlaps",
            "pending_or_outcome",
            "rate_limited",
            "refresh_token_invalid",
            "refresh_token_required",
            "request_body_too_large",
            "service_unavailable",
            "sign_in_cooldown",
            "storage_config_stopping",
            "unknown_orphans",
            "user_work_running",
            "username_taken");
    }

    [Fact]
    public void WorkItemStatus_IsItsNames()
        => EnumNames("WorkItemStatus").Should().Equal("Queued", "Running", "Succeeded", "Failed", "Cancelled");

    [Fact]
    public void WorkItemGroup_IsItsNames()
        => EnumNames("WorkItemGroup").Should().Equal("Active", "Finished");

    [Fact]
    public void WorkItemList_RequiresItsGroupByName()
    {
        var group = composed.Value.Paths["/api/v1/admin/work-items"].Operations![HttpMethod.Get].Parameters!
            .Should().ContainSingle(parameter => parameter.Name == "group").Which;

        group.Required.Should().BeTrue();
        group.Schema.Should().BeOfType<OpenApiSchemaReference>().Which.Reference.Id.Should().Be("WorkItemGroup");
    }

    [Fact]
    public void LibraryList_IsItsSlugs()
        => EnumNames("LibraryList").Should().Equal("removed", "undated");

    [Fact]
    public void LibraryVisit_NamesItsListBySlug()
    {
        var list = composed.Value.Paths["/api/v1/library/{list}/visit"].Operations![HttpMethod.Put].Parameters!
            .Should().ContainSingle(parameter => parameter.Name == "list").Which;

        list.Schema.Should().BeOfType<OpenApiSchemaReference>().Which.Reference.Id.Should().Be("LibraryList");
    }

    [Fact]
    public void ShelfDto_CarriesAtMostTheReadersCovers()
        => composed.Value.Components!.Schemas!["ShelfDto"].Properties!["covers"].MaxItems.Should().Be(3);

    [Fact]
    public void WorkKind_IsItsNames()
        => EnumNames("WorkKind").Should().Equal(
            "TokenCleanup", "WorkItemRetention", "Crawl", "BurstDetection", "ProxySweep", "ProxyDeletion", "CompactPreview", "AssetPurge");

    [Fact]
    public void PublishedMediaType_IsItsNames()
        => EnumNames("PublishedMediaType").Should().Equal("Image", "Video", "LivePhoto");

    [Fact]
    public void SoftDeleteReason_IsItsNames()
        => EnumNames("SoftDeleteReason").Should().Equal("Missing", "Overwritten", "Superseded");

    [Fact]
    public void ScheduleState_IsItsNames()
        => EnumNames("ScheduleState").Should().Equal("Upcoming", "Due", "Active");

    [Fact]
    public void QueueableWorkKind_IsItsNames()
        => EnumNames("QueueableWorkKind").Should().Equal("Crawl", "BurstDetection", "CompactPreview");

    [Theory]
    [InlineData("WorkItemDto", "kind", "WorkKind")]
    [InlineData("WorkerItemDto", "kind", "WorkKind")]
    [InlineData("WorkerAbandonedDto", "kind", "WorkKind")]
    [InlineData("WorkScheduleDto", "kind", "WorkKind")]
    [InlineData("WorkScheduleLineDto", "state", "ScheduleState")]
    [InlineData("WorkItemDto", "status", "WorkItemStatus")]
    [InlineData("AssetDto", "mediaType", "PublishedMediaType")]
    [InlineData("ListedAssetDto", "mediaType", "PublishedMediaType")]
    [InlineData("SoftDeletedAssetDto", "mediaType", "PublishedMediaType")]
    [InlineData("ShelfCoverDto", "mediaType", "PublishedMediaType")]
    [InlineData("SoftDeletedAssetDto", "reason", "SoftDeleteReason")]
    [InlineData("QueueWorkRequest", "kind", "QueueableWorkKind")]
    public void Dto_NamesItsEnums(string dto, string property, string schema)
        => composed.Value.Components!.Schemas![dto].Properties!.Should().ContainKey(property)
            .WhoseValue.Should().BeOfType<OpenApiSchemaReference>().Which.Reference.Id.Should().Be(schema);

    [Fact]
    public void CreateAdminUserRequest_AdminFlagIsAnOptionalBoolean()
    {
        var request = composed.Value.Components!.Schemas!["CreateAdminUserRequest"];

        Assert.Multiple(() =>
        {
            request.Required.Should().BeEquivalentTo("username", "email");
            request.Properties!["isAdmin"].Type.Should().Be(JsonSchemaType.Boolean);
        });
    }

    [Fact]
    public void AdminCreatedUserResponse_RequiresEveryField()
    {
        var response = composed.Value.Components!.Schemas!["AdminCreatedUserResponse"];

        response.Required.Should().BeEquivalentTo("id", "username", "email", "isAdmin", "temporaryPassword")
            .And.BeEquivalentTo(response.Properties!.Keys);
    }

    [Fact]
    public void Instant_IsAnIsoString()
    {
        var instant = composed.Value.Components!.Schemas!["Instant"];

        (instant.Type, instant.Format).Should().Be((JsonSchemaType.String, "date-time"));
    }

    [Fact]
    public void WorkResult_IsOneVariantPerKindDiscriminatedByKind()
    {
        var result = composed.Value.Components!.Schemas!["WorkResult"];

        result.Discriminator!.PropertyName.Should().Be("kind");
        result.Discriminator.Mapping!.Keys.Should().BeEquivalentTo(
            "TokenCleanup", "WorkItemRetention", "Crawl", "BurstDetection", "ProxySweep", "ProxyDeletion", "CompactPreview", "AssetPurge");
    }

    [Theory]
    [InlineData("WorkResultCrawlResult", "kind", "found", "ingested", "duplicates", "reconciliation", "skippedFailing")]
    [InlineData("WorkResultBurstDetectionResult", "kind", "checked", "created", "merged", "dissolved", "matched", "notMatched")]
    public void WorkResultVariant_RequiresEveryField(string variant, params string[] fields)
    {
        var schema = composed.Value.Components!.Schemas![variant];

        schema.Required.Should().Contain(fields).And.BeEquivalentTo(schema.Properties!.Keys);
    }

    [Fact]
    public void WorkItemDto_ResultIsTheUnionOrNull()
        => composed.Value.Components!.Schemas!["WorkItemDto"].Properties!["result"].OneOf!
            .OfType<OpenApiSchemaReference>().Should().ContainSingle().Which.Reference.Id.Should().Be("WorkResult");

    private IEnumerable<string> EnumNames(string schema)
    {
        var described = composed.Value.Components!.Schemas![schema];
        described.Type.Should().Be(JsonSchemaType.String);
        return described.Enum!.Select(value => value.GetValue<string>());
    }

    [Fact]
    public void Document_DescribesEveryRouteButHealthz()
    {
        var described = composed.Value.Paths
            .SelectMany(path => path.Value.Operations!.Keys.Select(method => $"{method.Method} {path.Key}"));
        var mapped = table.Routes
            .Where(route => route.Pattern != "/api/v1/healthz")
            .Select(route => $"{route.Method} {RouteConstraint().Replace(route.Pattern, "{$1}")}");

        described.Should().BeEquivalentTo(mapped);
    }

    [Fact]
    public void Numbers_AreNeverStrings()
    {
        var schemas = composed.Value.Components!.Schemas!.Values
            .SelectMany(schema => schema.Properties?.Values ?? [])
            .Concat(composed.Value.Paths.Values
                .SelectMany(path => path.Operations!.Values)
                .SelectMany(operation => operation.Parameters ?? [])
                .Select(parameter => parameter.Schema!))
            .Where(schema => schema.Format is "int32" or "int64" or "double")
            .ToList();

        schemas.Should().NotBeEmpty();
        schemas.Should().AllSatisfy(schema => schema.Type!.Value.HasFlag(JsonSchemaType.String).Should().BeFalse());
    }

    [Fact]
    public void RecentDaysLimit_IsAWholeNumberUpToTheMostRecentDays()
    {
        var parameters = composed.Value.Paths["/api/v1/flashbacks/days"].Operations![HttpMethod.Get].Parameters!;

        parameters.Select(parameter => (parameter.Name, parameter.Schema!.Type, parameter.Schema.Minimum, parameter.Schema.Maximum))
            .Should().Equal(
                ("before", JsonSchemaType.String, null, null),
                ("since", JsonSchemaType.String, null, null),
                ("limit", JsonSchemaType.Integer, "1", "366"));
    }

    [Theory]
    [InlineData("blur", JsonSchemaType.Integer, "0", "24", "1")]
    [InlineData("opacity", JsonSchemaType.Number, "0.20", "0.95", "0.05")]
    public void GlassValue_PublishesItsLimitsAndSteps(string property, JsonSchemaType type, string minimum, string maximum, string step)
    {
        var schema = composed.Value.Components!.Schemas!["GlassValue"];
        var part = schema.Properties![property];

        (part.Type, part.Minimum, part.Maximum, part.MultipleOf).Should().Be((type, minimum, maximum, decimal.Parse(step, CultureInfo.InvariantCulture)));
        schema.Required.Should().BeEquivalentTo("blur", "opacity");
    }

    [Fact]
    public void Document_IsTitledAfterTheApi()
        => composed.Value.Info.Title.Should().Be("Anichron.API | v1");

    private int OperationCount() => composed.Value.Paths.Sum(path => path.Value.Operations!.Count);

    private static string Described(IOpenApiMediaType media)
        => media.ItemSchema?.Properties is { } itemProperties ? SchemaName(itemProperties["data"]) + " items" : SchemaName(media.Schema);

    private static string SchemaName(IOpenApiSchema? schema)
        => schema switch
        {
            OpenApiSchemaReference reference => reference.Reference.Id!,
            { Type: JsonSchemaType.Array, Items: { } items } => SchemaName(items) + "[]",
            _ => string.Empty,
        };
}
