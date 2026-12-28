using Anichron.Tools.Terminal;

namespace Anichron.Tools.HandsOn;

/// <summary>What <c>verify</c> was given.</summary>
/// <param name="Report">The report whose findings are asked again; <c>null</c> for the picked device's latest run.</param>
/// <param name="All">Whether a finding is asked whatever became of its issue.</param>
internal sealed record VerifyRequest(string? Report, bool All);

/// <summary>Findings to ask again.</summary>
/// <param name="Continued">The report that asks them already; <c>null</c> to start one.</param>
/// <param name="Run">What a started one says of its run.</param>
/// <param name="Legs">What it asks, in order.</param>
internal sealed record VerifyPlan(RunReport? Continued, RunDetails Run, IReadOnlyList<Leg> Legs);

/// <summary>
/// Chooses the findings of a report that are asked again (<see cref="FindingSorter"/>), and lists the others. An unfinished
/// report that verifies the same one is continued, with what it answered.
/// </summary>
/// <param name="checklist">The checks as they are now.</param>
/// <param name="reports">The reports.</param>
/// <param name="prompts">What it asks and says.</param>
/// <param name="preflight">Gets the testbed ready.</param>
/// <param name="seams">GitHub, git, and the terminal they may ask at.</param>
internal sealed class Verification(Checklist checklist, ReportFolder reports, Prompts prompts, TestbedPreflight preflight, WizardSeams seams)
{
    /// <summary>Plans the run; <c>null</c> when nothing is asked again.</summary>
    /// <param name="request">What was given.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">There is no such report, or the testbed or GitHub is not ready.</exception>
    public async Task<VerifyPlan?> PlanAsync(VerifyRequest request, CancellationToken ct)
    {
        var (device, verified) = request.Report is { } path ? Named(path) : await LatestAsync(ct);
        var name = Path.GetFileName(verified.Path);
        var all = reports.Of(device.Id);
        var continued = all.LastOrDefault(report => !report.IsFinished && report.Verifies == name);
        var findings = Finding.Of(verified, [.. all.Where(report => report != continued)]);
        if (findings.Count == 0)
        {
            await prompts.SayAsync($"{verified.Path} has no findings.\n");
            return null;
        }

        var build = continued is null ? await preflight.NewRunAsync(ct) : await preflight.ResumeAsync(continued.Build, ct);
        var sorted = await seams.Keys.LendAsync(() => new FindingSorter(seams.GitHub, seams.Git, build).SortAsync(findings, request.All, ct));
        var answered = continued?.AnsweredKeys ?? new HashSet<string>();
        var asked = sorted.Where(finding => finding.NotAsked is null || answered.Contains(KeyOf(finding))).ToList();
        await ListAsync(verified, continued, asked, [.. sorted.Except(asked)]);
        if (asked.Count == 0)
            return null;
        await prompts.ChooseAsync([Choice.Enter("start"), Choice.Stop], ct);
        return new VerifyPlan(continued, new RunDetails(device, null, build) { Verifies = name }, LegsOf(asked));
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
        return reports.Of(device.Id).LastOrDefault(report => report.Verifies is null) is { } report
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

    private static string KeyOf(SortedFinding finding) => Result.KeyOf(finding.Finding.Result.Id, finding.Finding.Result.AnsweredAt);

    /// <summary>
    /// The legs that ask the findings, each on its check as it is now, in its area's flow. One whose check is gone is asked as
    /// it was recorded, last in its area; one whose area is gone too, after the others and without a setup.
    /// </summary>
    /// <param name="asked">The findings.</param>
    private List<Leg> LegsOf(List<SortedFinding> asked)
    {
        var known = checklist.Areas.SelectMany(area => area.Checks).Select(check => check.Id).ToHashSet();
        var gone = asked.Where(finding => !known.Contains(finding.Finding.Result.Id)).ToLookup(finding => finding.Finding.Result.Area ?? "");
        var areas = checklist.Areas
            .Select(area => area with { Steps = [.. area.Steps.Select(step => Asking(step, asked)).Where(step => step.Checks.Count > 0), .. gone[area.Id].Select(Recorded)] })
            .Concat(gone.Where(area => checklist.Areas.All(other => other.Id != area.Key))
                .Select(area => new Area(area.Key, area.Key, "The checks no longer have this area.", "Where the finding was", "") { Steps = [.. area.Select(Recorded)] }))
            .ToList();
        return [.. Leg.Plan(checklist with { Areas = areas }, area => [.. area.Checks]).Where(leg => leg.Checks.Count > 0)];
    }

    private static Step Asking(Step step, List<SortedFinding> asked)
        => step with { Checks = [.. step.Checks.SelectMany(check => asked.Where(finding => finding.Finding.Result.Id == check.Id).Select(finding => check with { Verifies = finding }))] };

    private Step Recorded(SortedFinding finding)
    {
        var result = finding.Finding.Result;
        var check = new Check(result.Id, result.Do ?? result.Text ?? "", result.See ?? "What was found no longer shows.", result.IsBlocking)
        {
            Refs = [.. result.Refs],
            Needs = checklist.Conditions.FirstOrDefault(condition => condition.Id == result.Needs)?.Id,
            Verifies = finding,
        };
        return new Step(check.Do) { Checks = [check] };
    }
}
