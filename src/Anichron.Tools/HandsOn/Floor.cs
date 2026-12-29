using System.Text.Json;
using System.Text.Json.Nodes;

namespace Anichron.Tools.HandsOn;

/// <summary>What the floor simulator's finished reports say of one commit; it passed when both lists are empty.</summary>
/// <param name="Commit">The commit both images were built from.</param>
/// <param name="Findings">The blocking checks whose latest answer is a finding.</param>
/// <param name="Unanswered">The blocking checks without an answer.</param>
internal sealed record FloorResult(string Commit, IReadOnlyList<string> Findings, IReadOnlyList<string> Unanswered);

/// <summary>The blocking checks of the oldest iOS the app supports, by the commit they were answered on.</summary>
internal static class Floor
{
    private const string device = "ios-floor-simulator";

    private static JsonSerializerOptions Format => new(JsonSerializerDefaults.Web);

    /// <summary>
    /// A line of JSON, a <see cref="FloorResult"/> for each commit with a finished report. An answer counts when the API and
    /// the Worker both ran the commit; a skip is none, and a check never asked is left out.
    /// </summary>
    /// <param name="areas">Every area.</param>
    /// <param name="reports">The reports.</param>
    /// <exception cref="ToolStopException">No blocking check is asked on the simulator, so no report could say anything.</exception>
    public static string Read(IReadOnlyList<Area> areas, ReportFolder reports)
    {
        var blocking = areas.SelectMany(area => area.Checks)
            .Where(check => check.Blocking && !check.NotCovered && check.Devices.Contains(device))
            .Select(check => check.Id)
            .ToList();
        if (blocking.Count == 0)
            throw new ToolStopException($"no blocking check is asked on the device {device}");
        var finished = reports.Of(device).Where(report => report.IsFinished).ToList();
        var answers = finished.SelectMany(report => report.Results.Select(result => (Commit: CommitOf(result, report), Result: result)))
            .Where(answer => answer.Commit is not null)
            .ToLookup(answer => answer.Commit!, answer => answer.Result);
        var results = finished.Select(report => CommitOf(report.Build)).OfType<string>()
            .Union(answers.Select(commit => commit.Key))
            .Select(commit => ResultOf(commit, answers[commit], blocking));
        return JsonSerializer.Serialize(results, Format);
    }

    private static FloorResult ResultOf(string commit, IEnumerable<Result> answers, IReadOnlyList<string> blocking)
    {
        var latest = answers.Where(result => result.Answer != AnswerKinds.Skip).OrderBy(result => result.AnsweredAt, StringComparer.Ordinal).GroupBy(result => result.Id).ToDictionary(check => check.Key, check => check.Last());
        return new FloorResult(
            commit,
            [.. blocking.Where(id => latest.TryGetValue(id, out var result) && result.Answer == AnswerKinds.Finding)],
            [.. blocking.Where(id => !latest.ContainsKey(id))]);
    }

    private static string? CommitOf(Result result, RunReport report)
        => CommitOf(result.Json.TryGetPropertyValue("build", out var own) ? own : report.Build);

    private static string? CommitOf(JsonNode? build)
    {
        var revisions = TestbedBuild.Services.Select(service => TestbedBuild.RevisionOf(build, service.Key)).Distinct().ToList();
        return revisions is [{ Length: > 0 } commit] ? commit : null;
    }
}
