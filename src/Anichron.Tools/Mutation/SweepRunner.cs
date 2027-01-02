using Anichron.Tools.Processes;
using Anichron.Tools.Stryker.Runs;

namespace Anichron.Tools.Mutation;

/// <summary>One Stryker run.</summary>
/// <param name="Project">The csproj path.</param>
/// <param name="Args">Its arguments for <c>scripts/stryker-sweep.sh</c>.</param>
/// <param name="Whole">Why it mutates the whole project, or <c>null</c> when it does not.</param>
/// <param name="Files">The files it is scoped to, relative to <c>src/</c>.</param>
internal sealed record Sweep(string Project, IReadOnlyList<string> Args, string? Whole, IReadOnlyList<string> Files)
{
    public string Folder => MutationSetup.FolderOf(Project);

    public static Sweep Of(string project, MutationSetup setup, IEnumerable<string> files)
    {
        string[] scope = [.. files];
        return new(project, ["--project", Path.GetFileName(project), .. scope.SelectMany(file => new[] { "-m", $"**/{file}" }), .. setup.Exclusions], null, scope);
    }

    public static Sweep OfAll(string project, MutationSetup setup, string reason)
        => new(project, ["--project", Path.GetFileName(project), .. setup.Exclusions], reason, []);
}

/// <summary>What <see cref="SweepRunner"/> runs.</summary>
/// <param name="Root">The checkout's top level.</param>
/// <param name="Setup">Its setup.</param>
/// <param name="EveryChange">The folder of every target project a change is mutated in, swept or not.</param>
/// <param name="Sweeps">The Stryker runs.</param>
/// <param name="Tested">The folders of the projects whose unit tests run first, or <c>null</c> for the whole suite.</param>
/// <param name="MergeBase">The merge-base it was planned from, if any.</param>
/// <param name="Retest">What a retest rests on.</param>
internal sealed record SweepPlan(
    string Root,
    MutationSetup Setup,
    IReadOnlyList<string> EveryChange,
    IReadOnlyList<Sweep> Sweeps,
    IReadOnlyList<string>? Tested,
    string? MergeBase,
    RetestOf? Retest = null)
{
    public string Src => Path.Combine(Root, "src");

    /// <summary>What every target's run is built from: a change to a project this plan does not sweep is recorded too.</summary>
    public IReadOnlyList<string> Compared() => Setup.InputsOf(Src, EveryChange);
}

/// <summary>What came of a plan.</summary>
/// <param name="ExitCode">1 when a unit test failed, else the worst Stryker run's.</param>
/// <param name="Mutated">Whether the unit tests passed, so that Stryker ran.</param>
internal sealed record SweepOutcome(int ExitCode, bool Mutated);

/// <summary>
/// Runs a plan's unit tests, then <c>scripts/stryker-sweep.sh</c> over each project against its own unit test project,
/// one after another under the heavy lock, each with a <c>TMPDIR</c> and a report folder of its own. A failing unit
/// test runs no Stryker. It deletes the temporary directories once the turns have ended.
/// </summary>
/// <param name="scripts">The scripts it runs.</param>
/// <param name="recorder">Records the run.</param>
/// <param name="expect">Keeps the turns of its steps together.</param>
/// <param name="output">Where its progress goes.</param>
/// <param name="error">Where it says that unit tests failed.</param>
/// <param name="temporaryRoot">Where the runs' temporary directories go: the <c>TMPDIR</c>.</param>
internal sealed class SweepRunner(
    IMutationScripts scripts, RunRecorder recorder, ExpectTurns expect, TextWriter output, TextWriter error, string temporaryRoot)
{
    public async Task<SweepOutcome> RunAsync(SweepPlan plan, CancellationToken ct)
    {
        var mutated = false;
        using var temporary = new ScratchDirectory(temporaryRoot, "mutation-changed.");
        var exitCode = await expect(
            token => recorder.RunAsync(
                plan.MergeBase,
                plan.Retest,
                [.. plan.Sweeps.Select(sweep => sweep.Folder)],
                async () =>
                {
                    if (!await UnitTestsPassAsync(plan, token))
                    {
                        await Lines.WriteAsync(error, "== unit tests failed: fix them before mutating; a failing test fails its project's Stryker run");
                        return 1;
                    }

                    mutated = true;
                    var worst = 0;
                    foreach (var sweep in plan.Sweeps)
                        worst = Math.Max(worst, await SweepAsync(plan, sweep, temporary, token));
                    return worst;
                },
                token),
            ct);
        return new SweepOutcome(exitCode, mutated);
    }

    private async Task<int> SweepAsync(SweepPlan plan, Sweep sweep, ScratchDirectory temporary, CancellationToken ct)
    {
        var name = Path.GetFileNameWithoutExtension(sweep.Project);
        var reports = Path.Combine(plan.Src, sweep.Folder, "StrykerOutput", Path.GetFileName(temporary.Path));
        var step = new RecordedStep(sweep.Folder, MutationStep.Mutation, SweepPhases.Stryker)
        {
            Whole = sweep.Whole,
            Files = [.. sweep.Files.Select(file => MutationOptions.Src + file)],
            Inputs = () => plan.Setup.InputsOf(plan.Src, sweep.Folder),
            Compared = plan.Compared,
            Results = () => new SweepReport(plan.Root, reports).Results,
        };
        await Lines.WriteAsync(output, $"== {name}");
        var status = await recorder.StepAsync(
            step,
            shown => scripts.SweepAsync(plan.Root, step.Turn, sweep.Args, Directory.CreateDirectory(Path.Combine(temporary.Path, name)).FullName, reports, shown, ct),
            ct);
        await Lines.WriteAsync(output, $"== {name}: exit {status}");
        return status;
    }

    private async Task<bool> UnitTestsPassAsync(SweepPlan plan, CancellationToken ct)
    {
        if (plan.Tested is null)
        {
            await Lines.WriteAsync(output, "== unit tests");
            return await TestsPassAsync(plan, null, ct);
        }

        var passed = true;
        foreach (var project in plan.Tested)
        {
            await Lines.WriteAsync(output, $"== {project}: unit tests");
            passed &= await TestsPassAsync(plan, project, ct);
        }

        return passed;
    }

    private async Task<bool> TestsPassAsync(SweepPlan plan, string? project, CancellationToken ct)
    {
        var step = new RecordedStep(project ?? "every project", MutationStep.UnitTests, SweepPhases.UnitTests)
        {
            Inputs = () => project is null ? ["src"] : plan.Setup.InputsOf(plan.Src, project),
            Compared = plan.Compared,
        };
        return await recorder.StepAsync(step, shown => scripts.UnitTestsAsync(plan.Root, project, shown, ct), ct) == 0;
    }
}
