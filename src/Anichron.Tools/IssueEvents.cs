using static Anichron.Tools.GhCli;

namespace Anichron.Tools;

/// <summary>An event on an issue or a PR.</summary>
/// <param name="Event">Its kind: <c>labeled</c>, <c>ready_for_review</c>, ….</param>
/// <param name="CreatedAt">When it happened.</param>
/// <param name="Label">The label a <c>labeled</c> or <c>unlabeled</c> event names, else <c>null</c>.</param>
internal sealed record IssueEvent(string Event, DateTimeOffset CreatedAt, string? Label);

/// <summary>Reads an issue's or a PR's events through <see cref="GhCli"/>.</summary>
internal static class IssueEvents
{
    /// <summary>Every event on <paramref name="number"/>, oldest first.</summary>
    /// <param name="gh">Runs <c>gh</c>.</param>
    /// <param name="number">The issue or PR.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="GitHubException">The call failed, or a page cannot be read.</exception>
    public static async Task<IReadOnlyList<IssueEvent>> ReadAsync(GhCli gh, int number, CancellationToken ct)
    {
        var pages = await gh.PagesAsync<List<EventJson>>(
            ["api", "--paginate", $"repos/{{owner}}/{{repo}}/issues/{Argument(number)}/events?per_page=100"], SnakeCase, ct);
        return [.. pages.SelectMany(page => page).Select(e => new IssueEvent(e.Event, e.CreatedAt, e.Label?.Name))];
    }

    private sealed record Named(string Name);

    private sealed record EventJson(string Event, DateTimeOffset CreatedAt, Named? Label = null);
}
