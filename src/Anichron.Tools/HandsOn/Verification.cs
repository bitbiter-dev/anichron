using Anichron.Tools.Terminal;

namespace Anichron.Tools.HandsOn;

/// <summary>
/// Chooses the findings of a report that are asked again (<see cref="FindingSorter"/>), and lists the others. An unfinished
/// report that verifies the same one is continued, with what it answered.
/// </summary>
/// <param name="request">What was given.</param>
/// <param name="tools">What it works with.</param>
internal sealed class Verification(VerifyRequest request, PlanTools tools) : IRunPlanner
{
    private readonly Checklist checklist = tools.Checklist;
    private readonly Prompts prompts = tools.Prompts;

    public RunReport? Resumable { get; private set; }

    public string ArgumentsToResume(RunReport report) => $" verify {Path.Combine(report.Folder, report.Verifies!)}{(request.All ? " --all" : "")}";

    public async Task<RunPlan?> PlanAsync(CancellationToken ct)
    {
        var (device, verified) = request.Report is { } path ? Named(path) : await LatestAsync(ct);
        var name = Path.GetFileName(verified.Path);
        var all = tools.Reports.Of(device.Id);
        var continued = all.LastOrDefault(report => !report.IsFinished && report.Verifies == name);
        var findings = Finding.Of(verified, [.. all.Where(report => report != continued)]);
        if (findings.Count == 0)
        {
            await prompts.SayAsync($"{verified.Path} has no findings.\n");
            return null;
        }

        var build = continued is null ? await tools.Preflight.NewRunAsync(ct) : await tools.Preflight.ResumeAsync(continued.Build, ct);
        var sorted = await tools.Seams.Keys.LendAsync(() => new FindingSorter(tools.Seams.GitHub, tools.Seams.Git, build).SortAsync(findings, request.All, ct));
        var answered = continued?.AnsweredKeys ?? new HashSet<string>();
        var asked = sorted.Where(finding => finding.NotAsked is null || (answered.Contains(finding.Finding.Key) && !finding.Finding.IsAskedAgainSince)).ToList();
        await ListAsync(verified, continued, asked, [.. sorted.Except(asked)]);
        if (asked.Count == 0)
            return null;
        await prompts.ChooseAsync([Choice.Enter("start"), Choice.Stop], ct);
        Resumable = continued ?? await tools.NewReportAsync(new RunDetails(device, null, build) { Verifies = name }, ct);
        return new RunPlan(Resumable, LegsOf(asked));
    }

    private (Device Device, RunReport Report) Named(string path)
    {
        var report = RunReport.LoadNamed(path);
        if (report.Verifies is { } verified)
            throw new ToolStopException($"{path} asks the findings of {verified} again: name that one");
        return checklist.Devices.FirstOrDefault(device => device.Id == report.Device) is { } device
            ? (device, report)
            : throw new ToolStopException($"{path} is of a device the checks don't have: {report.Device}");
    }

    private async Task<(Device Device, RunReport Report)> LatestAsync(CancellationToken ct)
    {
        var device = await prompts.PickAsync("Device?", checklist.Devices, device => device.Name, ct);
        return tools.Reports.Of(device.Id).LastOrDefault(report => report.Verifies is null) is { } report
            ? (device, report)
            : throw new ToolStopException($"there is no report of {device.Name}");
    }

    private async Task ListAsync(RunReport verified, RunReport? continued, List<SortedFinding> asked, IReadOnlyList<SortedFinding> others)
    {
        if (continued is not null)
            await prompts.SayAsync($"Resuming {continued.Path}.\n");
        await prompts.SayAsync($"Asked again: {asked.Count} of {asked.Count + others.Count} findings of {verified.Path}\n");
        foreach (var (finding, _, reason) in others.Where(other => other.Finding.Dropped is null))
            await prompts.SayAsync($"  not {finding.Result.Id}, {reason}: {finding.Line}\n");
        var dropped = others.Count(other => other.Finding.Dropped is not null);
        if (dropped > 0)
            await prompts.SayAsync($"  not {dropped} dropped\n");
    }

    /// <summary>
    /// The legs that ask the findings, each on its check as it is now, in its area's flow. One whose check is gone is asked as
    /// it was recorded, last in its area; one whose area is gone too, after the others and without a setup.
    /// </summary>
    /// <param name="asked">The findings.</param>
    private List<Leg> LegsOf(List<SortedFinding> asked)
    {
        var known = checklist.Areas.SelectMany(area => area.Checks).Select(check => check.Id).ToHashSet();
        var gone = asked.Where(finding => !known.Contains(finding.Finding.Result.Id)).ToLookup(finding => finding.Finding.Result.Area!);
        var areas = checklist.Areas
            .Select(area => area with { Steps = [.. area.Steps.Select(step => Asking(step, asked)), .. gone[area.Id].Select(Recorded)] })
            .Concat(gone.Where(area => checklist.Areas.All(other => other.Id != area.Key))
                .Select(area => Area.Gone(area.Key) with { Steps = [.. area.Select(Recorded)] }))
            .ToList();
        return [.. Leg.Plan(checklist with { Areas = areas }, area => [.. area.Checks]).Where(leg => leg.Checks.Count > 0)];
    }

    private static Step Asking(Step step, List<SortedFinding> asked)
        => step with { Checks = [.. step.Checks.SelectMany(check => asked.Where(finding => finding.Finding.Result.Id == check.Id).Select(finding => check with { Verifies = finding }))] };

    private Step Recorded(SortedFinding finding)
    {
        var result = finding.Finding.Result;
        var check = result.AsCheck() with
        {
            See = result.See ?? "What was found no longer shows.",
            Needs = checklist.Conditions.FirstOrDefault(condition => condition.Id == result.Needs)?.Id,
            Verifies = finding,
        };
        return new Step(check.Do) { Checks = [check] };
    }
}
