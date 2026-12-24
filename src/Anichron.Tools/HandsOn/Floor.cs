using System.Text.Json;

namespace Anichron.Tools.HandsOn;

/// <summary>What the floor simulator's finished reports say of one commit; it passed when both lists are empty.</summary>
/// <param name="Commit">The commit both images were built from.</param>
/// <param name="Issues">The blocking checks whose latest answer is an issue.</param>
/// <param name="Unanswered">The blocking checks without an answer.</param>
internal sealed record FloorResult(string Commit, IReadOnlyList<string> Issues, IReadOnlyList<string> Unanswered);

/// <summary>The blocking checks of the oldest iOS the app supports, by the commit they were answered on.</summary>
internal static class Floor
{
    private const string device = "ios-floor-simulator";

    private static JsonSerializerOptions Format => new(JsonSerializerDefaults.Web);

    /// <summary>
    /// A line of JSON, a <see cref="FloorResult"/> for each commit with an answer. An answer counts when the API and the
    /// Worker both ran the commit; a skip is none, and a check never asked is left out.
    /// </summary>
    /// <param name="areas">Every area.</param>
    /// <param name="reports">The reports.</param>
    public static string Read(IReadOnlyList<Area> areas, ReportFolder reports)
    {
        var blocking = areas.SelectMany(area => area.Checks)
            .Where(check => check.Blocking && !check.NotCovered && check.Devices.Contains(device))
            .Select(check => check.Id)
            .ToList();
        var results = reports.Of(device)
            .Where(report => report.IsFinished)
            .SelectMany(report => report.Results.Select(result => (Result: result, Commit: CommitOf(result, report))))
            .Where(answer => answer.Commit is not null && answer.Result.Answer != AnswerKinds.Skip && blocking.Contains(answer.Result.Id))
            .GroupBy(answer => answer.Commit!, answer => answer.Result)
            .Select(commit => ResultOf(commit.Key, [.. commit], blocking));
        return JsonSerializer.Serialize(results, Format);
    }

    private static FloorResult ResultOf(string commit, IReadOnlyList<Result> answers, IReadOnlyList<string> blocking)
    {
        var latest = answers.OrderBy(result => result.AnsweredAt, StringComparer.Ordinal).GroupBy(result => result.Id).ToDictionary(check => check.Key, check => check.Last());
        return new FloorResult(
            commit,
            [.. blocking.Where(id => latest.TryGetValue(id, out var result) && result.Answer == AnswerKinds.Issue)],
            [.. blocking.Where(id => !latest.ContainsKey(id))]);
    }

    private static string? CommitOf(Result result, RunReport report)
    {
        var build = result.Json.TryGetPropertyValue("build", out var own) ? own : report.Build;
        var revisions = TestbedBuild.Services.Select(service => TestbedBuild.RevisionOf(build, service.Key)).Distinct().ToList();
        return revisions is [{ Length: > 0 } commit] ? commit : null;
    }
}
