using Anichron.Tools.Terminal;

namespace Anichron.Tools.HandsOn;

/// <summary>What a walk asks, and where its answers go.</summary>
/// <param name="Report">The report, new or gone on with.</param>
/// <param name="Legs">What it asks, in order.</param>
internal sealed record RunPlan(RunReport Report, IReadOnlyList<Leg> Legs);

/// <summary>Plans what the wizard walks through.</summary>
internal interface IRunPlanner
{
    /// <summary>The report a run stopped now can be resumed from; <c>null</c> before there is one.</summary>
    RunReport? Resumable { get; }

    /// <summary>What <c>scripts/hands-on.sh</c> takes to resume a report, each argument after a blank.</summary>
    /// <param name="report">The report.</param>
    string ArgumentsToResume(RunReport report);

    /// <summary>Asks what it needs to, gets the testbed ready and plans; <c>null</c> when nothing is asked.</summary>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">It can't be planned, or the testbed is not ready.</exception>
    Task<RunPlan?> PlanAsync(CancellationToken ct);
}

/// <summary>What a planner works with.</summary>
/// <param name="Checklist">The checks as they are now.</param>
/// <param name="Reports">The reports.</param>
/// <param name="Prompts">What it asks and says.</param>
/// <param name="Preflight">Gets the testbed ready.</param>
/// <param name="Seams">The terminal, git, GitHub and the clock.</param>
internal sealed record PlanTools(Checklist Checklist, ReportFolder Reports, Prompts Prompts, TestbedPreflight Preflight, WizardSeams Seams)
{
    /// <summary>Starts a report, asking for the OS and browser versions and offering the device's last.</summary>
    /// <param name="run">What it says of its run.</param>
    /// <param name="ct">A signal.</param>
    public async Task<RunReport> NewReportAsync(RunDetails run, CancellationToken ct)
    {
        var last = Reports.Of(run.Device.Id) is [.., var newest] ? newest : null;
        var os = await Prompts.AskAsync("OS and version?", last?.Os ?? "", ct);
        var browser = await Prompts.AskAsync("Browser and version (or the app)?", last?.Browser ?? "", ct);
        return Reports.Start(run, os, browser, RunReport.Now(Seams.Clock));
    }
}

/// <summary>What the wizard was started for.</summary>
internal interface IWizardRequest
{
    /// <summary>What plans it.</summary>
    /// <param name="tools">What the planner works with.</param>
    IRunPlanner PlannerWith(PlanTools tools);
}

/// <summary>A run over the checks.</summary>
/// <param name="Named">The ids of the only checks to ask, in a new run; <c>null</c> to ask the maintainer.</param>
internal sealed record RunRequest(IReadOnlyList<string>? Named) : IWizardRequest
{
    public IRunPlanner PlannerWith(PlanTools tools) => new RunPlanner(Named, tools);
}

/// <summary>A report's findings, asked again.</summary>
/// <param name="Report">The report; <c>null</c> for the picked device's latest run.</param>
/// <param name="All">Whether a finding is asked whatever became of its issue.</param>
internal sealed record VerifyRequest(string? Report, bool All) : IWizardRequest
{
    public IRunPlanner PlannerWith(PlanTools tools) => new Verification(this, tools);
}
