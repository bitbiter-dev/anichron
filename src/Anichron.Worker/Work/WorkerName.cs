using Anichron.Worker.Settings;

namespace Anichron.Worker.Work;

/// <summary>The name a Worker claims items under and records its presence by.</summary>
internal static class WorkerName
{
    /// <summary>Its user, or <c>*</c> for every user, at its host. No username contains <c>*</c>.</summary>
    /// <param name="settings">Names the user a per-user Worker serves.</param>
    /// <param name="host">The machine the Worker runs on.</param>
    public static string Of(WorkerSettings settings, string host)
        => $"{(string.IsNullOrWhiteSpace(settings.User) ? "*" : settings.User)}@{host}";
}
