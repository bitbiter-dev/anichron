using Anichron.Tools.Terminal;

namespace Anichron.Tools.HandsOn;

/// <summary>
/// Plans a run over the checks: asks for the device, then resumes one of its unfinished reports (<see cref="UnfinishedRuns"/>)
/// or starts a new one.
/// </summary>
/// <remarks>
/// A resumed run keeps the report's scope and areas. A new one asks for the scope (<see cref="Scope"/>), the areas, and the
/// OS and browser versions. One started for named checks offers only the devices they all run on, and asks for neither
/// scope nor areas.
/// </remarks>
/// <param name="named">The ids of the only checks to ask; <c>null</c> when none were named.</param>
/// <param name="tools">What it works with.</param>
internal sealed class RunPlanner(IReadOnlyList<string>? named, PlanTools tools) : IRunPlanner
{
    private readonly Checklist checklist = tools.Checklist;
    private readonly Prompts prompts = tools.Prompts;
    private readonly CheckArchive archive = new(tools.Seams.Git);

    public RunReport? Resumable { get; private set; }

    public string ArgumentsToResume => "";

    public async Task<RunPlan?> PlanAsync(CancellationToken ct)
    {
        var device = await prompts.PickAsync("Device?", named is null ? checklist.Devices : DevicesOf(named), device => device.Name, ct);
        var unfinished = named is not null ? null : await new UnfinishedRuns(prompts, tools.Reports, checklist.Areas, archive, tools.Seams.Clock).PickAsync(device.Id, ct);
        var (report, selection) = unfinished is null
            ? await StartAsync(device, ct)
            : (unfinished, await ResumeAsync(unfinished, device, ct));
        return new RunPlan(report, selection.Plan(checklist));
    }

    private List<Device> DevicesOf(IReadOnlyList<string> checkIds)
    {
        var checks = checkIds.Select(id => checklist.Areas.SelectMany(area => area.Checks).FirstOrDefault(check => check.Id == id)
            ?? throw new ToolStopException($"there is no check {id}")).ToList();
        if (checks.Find(check => check.NotCovered) is { } never)
            throw new ToolStopException($"{never.Id} is never asked: its notCovered says why");
        var devices = checklist.Devices.Where(device => checks.TrueForAll(check => check.Devices.Contains(device.Id))).ToList();
        return devices.Count > 0 ? devices : throw new ToolStopException($"no device runs all of {string.Join(", ", checkIds)}");
    }

    private async Task<(RunReport Report, Selection Selection)> StartAsync(Device device, CancellationToken ct)
    {
        var build = await tools.Preflight.NewRunAsync(ct);
        var history = await HistoryAsync(device, ct);
        var selection = named is null
            ? await PickSelectionAsync(device, history, ct)
            : new Selection(device.Id, Scope.Every, null, history) { CheckIds = named };
        var run = new RunDetails(device, selection.Scope.Name, build) { Areas = selection.AreaIds, Checks = selection.CheckIds };
        Resumable = await tools.NewReportAsync(run, ct);
        return (Resumable, selection);
    }

    /// <summary>The device's history, read after the preflight, whose fetch may bring a build's commit.</summary>
    /// <param name="device">The device.</param>
    /// <param name="ct">A signal.</param>
    private Task<History> HistoryAsync(Device device, CancellationToken ct) => History.ReadAsync(tools.Reports.Of(device.Id), archive, ct);

    private async Task<Selection> PickSelectionAsync(Device device, History history, CancellationToken ct)
    {
        var scope = await prompts.PickAsync("Scope?", Scope.All, scope => scope.Label, ct);
        var everyArea = new Selection(device.Id, scope, null, history);
        return everyArea with { AreaIds = await PickAreasAsync(everyArea, ct) };
    }

    private async Task<IReadOnlyList<string>?> PickAreasAsync(Selection everyArea, CancellationToken ct)
    {
        var options = checklist.Areas.Where(area => everyArea.ChecksOf(area).Count > 0).ToList();
        if (options.Count == 0)
            return null;
        var picked = await prompts.PickAnyAsync("Areas (numbers, Enter for all)?", options, area => area.Name, ct);
        return picked.Count == 0 ? null : [.. picked.Select(area => area.Id)];
    }

    private async Task<Selection> ResumeAsync(RunReport report, Device device, CancellationToken ct)
    {
        var scope = Scope.Named(report.Scope) ?? throw new ToolStopException($"{report.Path} has an unknown scope: {report.Scope}");
        var areas = report.Areas?.Intersect(checklist.Areas.Select(area => area.Id)).ToList();
        if (areas is { Count: 0 })
            throw new ToolStopException($"{report.Path} has no area the checklist still has");
        if (report.Checks?.Intersect(checklist.Areas.SelectMany(area => area.Checks).Select(check => check.Id)).Any() == false)
            throw new ToolStopException($"{report.Path} has no check the checklist still has");
        Resumable = report;
        await prompts.SayAsync($"Resuming {report.Path} ({scope.Name}{(areas is null ? "" : $"; {string.Join(", ", areas)}")}).\n");
        await tools.Preflight.ResumeAsync(report.Build, ct);
        await prompts.ChooseAsync([Choice.Enter("go on"), Choice.Stop], ct);
        return new Selection(device.Id, scope, areas, await HistoryAsync(device, ct)) { CheckIds = report.Checks };
    }
}
