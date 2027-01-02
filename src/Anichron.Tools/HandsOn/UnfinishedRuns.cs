using Anichron.Tools.Terminal;

namespace Anichron.Tools.HandsOn;

/// <summary>
/// The menu of a device's unfinished runs: resume or abandon one, or start a new run. A report that verifies another is no run.
/// </summary>
/// <param name="prompts">What it asks.</param>
/// <param name="reports">The reports.</param>
/// <param name="areas">Every area, to count what a run has left.</param>
/// <param name="archive">The checks each answer's build had.</param>
/// <param name="clock">When a run was abandoned.</param>
internal sealed class UnfinishedRuns(Prompts prompts, ReportFolder reports, IReadOnlyList<Area> areas, CheckArchive archive, TimeProvider clock)
{
    private static Choice Abandon => new('a', "abandon");

    /// <summary>The report to resume, or <c>null</c> for a new run.</summary>
    /// <param name="deviceId">The device.</param>
    /// <param name="ct">A signal.</param>
    public async Task<RunReport?> PickAsync(string deviceId, CancellationToken ct)
    {
        while (true)
        {
            var all = reports.Of(deviceId);
            var unfinished = all.Where(report => !report.IsFinished && report.Verifies is null).Reverse().ToList();
            if (unfinished.Count == 0)
                return null;
            var history = await History.ReadAsync(all, archive, ct);
            await prompts.SayAsync("Unfinished runs:\n");
            var picked = await prompts.PickAsync(
                "Which run?", [.. unfinished, null], report => report is null ? "start a new run" : Line(report, deviceId, history), ct);
            if (picked is null)
                return null;
            var choice = await prompts.ChooseAsync([Choice.Enter("resume"), Abandon, new Choice('b', "back"), Choice.Stop], ct);
            if (choice.IsEnter)
                return picked;
            if (choice == Abandon)
            {
                picked.Abandon(RunReport.Now(clock));
                await prompts.SayAsync($"Abandoned {picked.Path}.\n");
            }
        }
    }

    private string Line(RunReport report, string deviceId, History history)
    {
        var progress = Scope.Named(report.Scope) is { } scope
            ? new Selection(deviceId, scope, report.Areas, history) { CheckIds = report.Checks }.Progress(areas, report.AnsweredKeys)
            : $"{report.Scope}: unknown scope";
        return $"started {report.Started}, {progress}, {TestbedBuild.Named(report.Build)}";
    }
}
