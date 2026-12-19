namespace Anichron.API.Infrastructure;

internal static class ApiPaths
{
    internal const string Root = "/api";
    internal const string Base = $"{Root}/v1";
    internal const string Healthz = $"{Base}/healthz";

    internal static bool IsApi(PathString path) => path.StartsWithSegments(Root);

    internal static class Auth
    {
        internal const string Group = "auth";
        internal const string Register = "/register";
        internal const string Login = "/login";
        internal const string LoginMobile = "/login/mobile";
        internal const string Refresh = "/refresh";
        internal const string Logout = "/logout";
    }

    internal static class Users
    {
        internal const string Group = "users";
        internal const string Me = "/me";
        internal const string ChangePassword = $"{Me}/password";
        internal const string Language = $"{Me}/language";
        internal const string Opening = $"{Me}/opening";
        internal const string Reactions = $"{Me}/reactions";
        internal const string YearChange = $"{Me}/year-change";
        internal const string Glass = $"{Me}/glass";

        internal const string ById = "{userId:guid}";
        internal const string PasswordReset = "{userId:guid}/password-reset";

        internal static string UserLocation(Guid userId)
            => $"{Base}/{Group}/{userId}";
    }

    internal static class Assets
    {
        internal const string Group = "assets";
        internal const string Interaction = "{assetId:guid}/interaction";
        internal const string Interactions = "interactions";
        internal const string Hidden = "hidden";
        internal const string Undated = "undated";
        internal const string SoftDeleted = "soft-deleted";
        internal const string Purges = "purges";
    }

    internal static class Proxies
    {
        internal const string Group = "proxies";
        internal const string Proxy = "{assetId:guid}/{type}";

        internal static string ProxyUrl(Guid assetId, string type, string contentHash)
            => $"{Group}/{assetId}/{type}?v={contentHash}";
    }

    internal static class WorkItems
    {
        internal const string Group = "admin/work-items";
        internal const string ById = "{workItemId:guid}";
        internal const string Events = "events";
        internal const string Counts = "counts";
        internal const string Cancel = $"{ById}/cancel";

        internal static string ItemLocation(Guid workItemId)
            => $"{Base}/{Group}/{workItemId}";
    }

    internal static class AdminStorageConfigs
    {
        internal const string Group = "admin/storage-configs";
        internal const string ById = "{configId:guid}";
        internal const string Disable = $"{ById}/disable";
        internal const string Enable = $"{ById}/enable";

        internal static string ConfigLocation(Guid configId)
            => $"{Base}/{Group}/{configId}";
    }

    internal static class Workers
    {
        internal const string Group = "admin/workers";
    }

    internal static class WorkSchedules
    {
        internal const string Group = "admin/work-schedules";
        internal const string ByKind = "{kind}";
    }

    internal static class ProxySweeps
    {
        internal const string Group = "admin/proxy-sweeps";
        internal const string Orphans = "{sweepId:guid}/orphans";
        internal const string Deletions = "{sweepId:guid}/deletions";
    }

    internal static class Bursts
    {
        internal const string Group = "bursts";
        internal const string Members = "{burstId:guid}/assets";
    }

    internal static class Library
    {
        internal const string Group = "library";
        internal const string List = "list";
        internal const string Visit = $"/{{{List}}}/visit";
    }

    internal static class Flashbacks
    {
        internal const string Group = "flashbacks";
        internal const string OnThisDay = "/on-this-day";
        internal const string Days = "/days";
        internal const string Seen = "/days/{date}/seen";
    }
}
