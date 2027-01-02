using NodaTime.Text;
using System.Net;

namespace Anichron.Tests.Integration.Privacy;

/// <summary>What a caller gets.</summary>
/// <param name="Status">The status.</param>
/// <param name="Sees">Exactly the assets and bursts the answer gives away.</param>
internal sealed record Answer(HttpStatusCode Status, params string[] Sees)
{
    /// <summary>Texts the answer holds.</summary>
    public IReadOnlyList<string> Holds { get; init; } = [];
}

/// <summary>One request, aimed at Mira's data wherever the route takes an id, and what each caller gets.</summary>
/// <param name="Route">The method and pattern as mapped.</param>
/// <param name="Path">The path and query, under the API's base path.</param>
internal sealed record RouteAttempt(string Route, string Path)
{
    public object? Body { get; init; }
    public required Answer Owner { get; init; }
    public required Answer Other { get; init; }
    public required Answer Admin { get; init; }
    public required Answer SignedOut { get; init; }

    public HttpMethod Method => new(Route[..Route.IndexOf(' ', StringComparison.Ordinal)]);
}

internal static class RouteAttempts
{
    /// <summary>
    /// Every route, reads before the writes that change what they answer.
    /// </summary>
    /// <param name="libraries">The seeded libraries.</param>
    public static IReadOnlyList<RouteAttempt> All(PrivateLibraries libraries)
        => [.. OpenRoutes(), .. UserRoutes(libraries), .. AdminRoutes(libraries)];

    /// <summary>The routes a signed-out caller may use: every caller gets the same.</summary>
    public static IReadOnlyList<RouteAttempt> OpenRoutes()
    {
        return
        [
            Open("GET /api/v1/healthz", "healthz", HttpStatusCode.OK),
            Open("POST /api/v1/auth/register", "auth/register", HttpStatusCode.UnprocessableEntity,
                new { username = PrivateLibraries.OwnerName, email = "mira@example.com", password = "a passphrase nobody has", inviteToken = "none" }),
            Open("POST /api/v1/auth/login", "auth/login", HttpStatusCode.Unauthorized,
                new { usernameOrEmail = PrivateLibraries.OwnerName, password = "not her passphrase" }),
            Open("POST /api/v1/auth/login/mobile", "auth/login/mobile", HttpStatusCode.Unauthorized,
                new { usernameOrEmail = PrivateLibraries.OwnerName, password = "not her passphrase" }),
            Open("POST /api/v1/auth/refresh", "auth/refresh", HttpStatusCode.Unauthorized, new { refreshToken = "none" }),
        ];
    }

    public static IReadOnlyList<RouteAttempt> UserRoutes(PrivateLibraries libraries)
    {
        var today = LocalDatePattern.Iso.Format(SystemClock.Instance.GetCurrentInstant().InUtc().Date);
        return
        [
            ForUsers("GET /api/v1/users/me", "users/me", HttpStatusCode.OK),
            ForUsers("GET /api/v1/flashbacks/on-this-day", "flashbacks/on-this-day?date=2026-07-04", HttpStatusCode.OK) with
            {
                Owner = new(HttpStatusCode.OK, "beach", "burst", "burst cover", "live photo", "live video") { Holds = ["\"seen\":true", "\"starred\":true"] },
                Other = new(HttpStatusCode.OK, "noah's") { Holds = ["\"seen\":false"] },
                Admin = new(HttpStatusCode.OK) { Holds = ["\"seen\":false"] },
            },
            ForUsers("GET /api/v1/flashbacks/days", "flashbacks/days?before=2026-07-05&since=2026-07-01&limit=7", HttpStatusCode.OK) with
            {
                Owner = new(HttpStatusCode.OK, "live photo", "live video") { Holds = ["\"seen\":true"] },
                Other = new(HttpStatusCode.OK, "noah's") { Holds = ["\"seen\":false"] },
            },
            ForUsers("GET /api/v1/library", "library", HttpStatusCode.OK) with
            {
                Owner = new(HttpStatusCode.OK, "hidden", "removed", "undated") { Holds = ["\"new\":true},\"undated\":", "\"new\":false}}"] },
                Other = new(HttpStatusCode.OK, "noah's undated") { Holds = ["\"new\":false},\"undated\":", "\"new\":true}}"] },
            },
            ForUsers("GET /api/v1/assets/hidden", "assets/hidden", HttpStatusCode.OK, "hidden"),
            ForUsers("GET /api/v1/assets/undated", "assets/undated", HttpStatusCode.OK, "undated") with
            {
                Other = new(HttpStatusCode.OK, "noah's undated"),
            },
            ForUsers("GET /api/v1/assets/soft-deleted", "assets/soft-deleted", HttpStatusCode.OK, "removed"),
            ForOwner("GET /api/v1/bursts/{burstId:guid}/assets", $"bursts/{libraries.Burst}/assets", "burst", "burst cover", "burst second"),
            Proxy(libraries, "beach", "thumbnail"),
            Proxy(libraries, "hidden", "preview"),
            Proxy(libraries, "undated", "thumbnail"),
            Proxy(libraries, "removed", "thumbnail"),
            Proxy(libraries, "burst second", "preview"),
            Proxy(libraries, "live video", "video"),

            ForOwner("PATCH /api/v1/assets/{assetId:guid}/interaction", $"assets/{libraries.IdOf("beach")}/interaction") with
            {
                Body = new { liked = true },
            },
            ForUsers("PATCH /api/v1/assets/interactions", "assets/interactions", HttpStatusCode.OK) with
            {
                Body = new { assetIds = libraries.AssetIds, hidden = true },
                Owner = new(HttpStatusCode.OK, "beach", "burst cover", "burst second", "hidden", "live photo", "live video", "undated"),
                Other = new(HttpStatusCode.OK, "noah's", "noah's undated"),
            },
            ForUsers("POST /api/v1/assets/purges", "assets/purges", HttpStatusCode.Accepted, "removed") with
            {
                Body = new { assetIds = libraries.AssetIds },
            },
            ForUsers("PUT /api/v1/flashbacks/days/{date}/seen", $"flashbacks/days/{today}/seen", HttpStatusCode.NoContent),
            ForUsers("PUT /api/v1/library/{list}/visit", "library/removed/visit", HttpStatusCode.NoContent),
            ForUsers("PUT /api/v1/users/me/language", "users/me/language", HttpStatusCode.NoContent) with { Body = new { language = "de-CH" } },
            ForUsers("PUT /api/v1/users/me/reactions", "users/me/reactions", HttpStatusCode.NoContent) with { Body = new { enabled = false } },
            ForUsers("PUT /api/v1/users/me/year-change", "users/me/year-change", HttpStatusCode.NoContent) with { Body = new { enabled = false } },
            ForUsers("PUT /api/v1/users/me/glass", "users/me/glass", HttpStatusCode.NoContent) with
            {
                Body = new { glass = new { blur = 20, opacity = 0.5m } },
            },
            ForUsers("POST /api/v1/users/me/password", "users/me/password", HttpStatusCode.BadRequest) with
            {
                Body = new { currentPassword = "not the passphrase", newPassword = "a passphrase nobody has" },
            },
            ForUsers("POST /api/v1/auth/logout", "auth/logout", HttpStatusCode.NoContent),
        ];
    }

    /// <summary>The admin's routes, those that take the owner's library away last.</summary>
    /// <param name="libraries">The seeded libraries.</param>
    public static IReadOnlyList<RouteAttempt> AdminRoutes(PrivateLibraries libraries)
    {
        var (owner, config) = (libraries.Owner, libraries.OwnersConfig);
        return
        [
            ForAdmin("GET /api/v1/users", "users", AboutOwner()),
            ForAdmin("GET /api/v1/users/{userId:guid}", $"users/{owner}", AboutOwner()),
            ForAdmin("GET /api/v1/admin/storage-configs", "admin/storage-configs", AboutOwner()),
            ForAdmin("GET /api/v1/admin/work-items", "admin/work-items?group=Finished", AboutOwner()),
            ForAdmin("GET /api/v1/admin/work-items/events", "admin/work-items/events", AboutOwner()),
            ForAdmin("GET /api/v1/admin/work-items/counts", "admin/work-items/counts", new(HttpStatusCode.OK) { Holds = ["\"finished\":2"] }),
            ForAdmin("GET /api/v1/admin/work-items/{workItemId:guid}", $"admin/work-items/{libraries.Purge}", AboutOwner()),
            ForAdmin("GET /api/v1/admin/workers", "admin/workers", AboutOwner()),
            ForAdmin("GET /api/v1/admin/work-schedules", "admin/work-schedules", AboutOwner()),
            ForAdmin("GET /api/v1/admin/proxy-sweeps/{sweepId:guid}/orphans", $"admin/proxy-sweeps/{libraries.Sweep}/orphans",
                new(HttpStatusCode.OK, "beach")),

            ForAdmin("PUT /api/v1/admin/work-schedules/{kind}", "admin/work-schedules/Crawl", AboutOwner()) with { Body = new { intervalHours = 5 } },
            ForAdmin("POST /api/v1/admin/work-items/{workItemId:guid}/cancel", $"admin/work-items/{libraries.Crawl}/cancel", AboutOwner()),
            ForAdmin("POST /api/v1/admin/work-items", "admin/work-items", AboutOwner(HttpStatusCode.Created)) with
            {
                Body = new { kind = "Crawl", storageConfigId = config },
            },
            ForAdmin("POST /api/v1/admin/proxy-sweeps", "admin/proxy-sweeps", new(HttpStatusCode.Accepted)),
            ForAdmin("POST /api/v1/admin/proxy-sweeps/{sweepId:guid}/deletions", $"admin/proxy-sweeps/{libraries.Sweep}/deletions",
                new(HttpStatusCode.Accepted)) with { Body = new { all = true } },
            ForAdmin("POST /api/v1/users", "users", new(HttpStatusCode.Created)) with
            {
                Body = new { username = "alice", email = "alice@example.com" },
            },
            ForAdmin("PATCH /api/v1/users/{userId:guid}", $"users/{owner}", AboutOwner()) with { Body = new { isAdmin = true } },
            ForAdmin("POST /api/v1/users/{userId:guid}/password-reset", $"users/{owner}/password-reset", new(HttpStatusCode.OK)),
            ForAdmin("POST /api/v1/admin/storage-configs", "admin/storage-configs", AboutOwner(HttpStatusCode.Created)) with
            {
                Body = new { userId = owner, rootPath = "/data/originals/mira-phone" },
            },
            ForAdmin("POST /api/v1/admin/storage-configs/{configId:guid}/disable", $"admin/storage-configs/{config}/disable", AboutOwner()),
            ForAdmin("POST /api/v1/admin/storage-configs/{configId:guid}/enable", $"admin/storage-configs/{config}/enable", AboutOwner()),
            ForAdmin("DELETE /api/v1/admin/storage-configs/{configId:guid}", $"admin/storage-configs/{config}", new(HttpStatusCode.NoContent)),
            ForAdmin("DELETE /api/v1/users/{userId:guid}", $"users/{owner}", new(HttpStatusCode.NoContent)),
        ];
    }

    private static Answer AboutOwner(HttpStatusCode status = HttpStatusCode.OK) => new(status) { Holds = [PrivateLibraries.OwnerName] };

    private static RouteAttempt Open(string route, string path, HttpStatusCode status, object? body = null)
        => new(route, path) { Body = body, Owner = new(status), Other = new(status), Admin = new(status), SignedOut = new(status) };

    private static RouteAttempt ForUsers(string route, string path, HttpStatusCode status, params string[] ownerSees)
        => new(route, path)
        {
            Owner = new(status, ownerSees),
            Other = new(status),
            Admin = new(status),
            SignedOut = new(HttpStatusCode.Unauthorized),
        };

    private static RouteAttempt ForOwner(string route, string path, params string[] ownerSees)
        => new(route, path)
        {
            Owner = new(HttpStatusCode.OK, ownerSees),
            Other = new(HttpStatusCode.NotFound),
            Admin = new(HttpStatusCode.NotFound),
            SignedOut = new(HttpStatusCode.Unauthorized),
        };

    private static RouteAttempt ForAdmin(string route, string path, Answer admin)
        => new(route, path)
        {
            Owner = new(HttpStatusCode.Forbidden),
            Other = new(HttpStatusCode.Forbidden),
            Admin = admin,
            SignedOut = new(HttpStatusCode.Unauthorized),
        };

    private static RouteAttempt Proxy(PrivateLibraries libraries, string asset, string type)
        => ForOwner("GET /api/v1/proxies/{assetId:guid}/{type}", $"proxies/{libraries.IdOf(asset)}/{type}?v={libraries.HashOf(asset)}", asset);
}
