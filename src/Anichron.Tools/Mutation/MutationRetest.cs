using Anichron.Tools.Stryker.Runs;
using System.Globalization;

namespace Anichron.Tools.Mutation;

/// <summary>
/// <c>scripts/mutation-changed.sh --retest</c>: retests whole each file in which an earlier run left a mutant
/// undetected and each source file changed since, and says what it left out.
/// </summary>
/// <remarks>
/// <para>
/// The earlier run is the branch's newest recorded one that measured what it planned (<see cref="Measured"/>) from this
/// run's merge-base, at a commit that still exists. It may be a retest itself. An older one is sound too: more has
/// changed since. Without one the retest refuses.
/// </para>
/// <para>
/// Changed since is what differs now from that run's commit, and what differed from it while the run went on, among the
/// files the target projects' runs are built from (<see cref="MutationSetup.InputsOf"/>). What each changed file
/// means for the retest: <see cref="RetestScope"/>.
/// </para>
/// </remarks>
/// <param name="git">The repository.</param>
/// <param name="checkout">Names the branch and where its runs are recorded.</param>
/// <param name="scripts">Lists the target projects.</param>
/// <param name="runner">Runs the retest.</param>
/// <param name="output">Where its result goes.</param>
internal sealed class MutationRetest(
    IMutationGit git, IRunGit checkout, IMutationScripts scripts, SweepRunner runner, TextWriter output)
{
    public async Task<int> RunAsync(MutationOptions options, CancellationToken ct)
    {
        var root = await git.TopLevelAsync(ct);
        var src = Path.Combine(root, "src");
        var setup = MutationSetup.Read(src);
        var mergeBase = await git.MergeBaseAsync(options.Base, ct) ?? throw options.NoMergeBase;
        var earlier = await EarlierAsync(mergeBase, ct);
        var targets = await scripts.ListedAsync(root, ct);

        var steps = MutationsOf(earlier).ToList();
        var inputs = targets.SelectMany(project => setup.InputsOf(src, MutationSetup.FolderOf(project))).Distinct().ToList();
        var changed = await git.ChangedAsync(earlier.Commit, inputs, deleted: true, ct);
        var undetected = steps.SelectMany(step => step.Results).Where(HasUndetected).Select(result => result.File);
        var scope = RetestScope.Of(
            root, setup, [.. targets.Select(MutationSetup.FolderOf)], [.. changed, .. steps.SelectMany(step => step.Uncommitted!), .. undetected], earlier.Retest?.Tests ?? []);
        if (scope.Refused.Count > 0)
            throw Refusal($"the earlier results no longer hold: {string.Join(' ', scope.Refused)}");

        var retest = new RetestOf(
            earlier.Retest?.Started ?? earlier.Started,
            earlier.Retest?.Commit ?? earlier.Commit,
            scope.TestsLeftOut,
            [.. scope.Support.Union(earlier.Retest?.Support ?? []).Order(StringComparer.Ordinal)]);
        var sweeps = targets
            .Select(project => Sweep.Of(project, setup, scope.FilesOf(MutationSetup.FolderOf(project))))
            .Where(sweep => sweep.Files.Count > 0)
            .ToList();
        var tested = targets.Select(MutationSetup.FolderOf)
            .Where(folder => scope.Tested.Contains(folder) || sweeps.Exists(sweep => sweep.Folder == folder))
            .ToList();
        var outcome = tested.Count == 0
            ? new SweepOutcome(0, Mutated: false)
            : await runner.RunAsync(new SweepPlan(root, setup, sweeps, tested, mergeBase, retest), ct);
        await Lines.WriteAsync(output, Result(retest, outcome.Mutated ? scope.Files : []));
        return outcome.ExitCode;
    }

    private async Task<MutationRun> EarlierAsync(string mergeBase, CancellationToken ct)
    {
        var branch = await checkout.BranchAsync(ct) ?? throw Refusal("a detached HEAD has no branch to find an earlier run of");
        var recorded = new RunStore(await checkout.CommonDirectoryAsync(ct)).Read().Runs;
        foreach (var run in recorded.Reverse().Where(run => run.Stack == MutationRun.Backend && run.Branch == branch && run.MergeBase == mergeBase && Measured(run)))
        {
            if (await git.HasCommitAsync(run.Commit, ct))
                return run;
        }

        throw Refusal($"no usable earlier run of {branch} from this merge-base is recorded");
    }

    /// <summary>
    /// Whether <paramref name="run"/> ended with a result for every mutant it planned: each Stryker run passed or left a
    /// mutant undetected, which explains its failure. One whose unit tests failed ran no Stryker.
    /// </summary>
    /// <param name="run">A recorded run.</param>
    private static bool Measured(MutationRun run)
        => run.ExitCode is not null
            && MutationsOf(run).Any()
            && MutationsOf(run).All(step => step.Uncommitted is not null && (step.ExitCode == 0 || step.Results.Any(HasUndetected)));

    private static IEnumerable<MutationStep> MutationsOf(MutationRun run) => run.Steps.Where(step => step.Kind == MutationStep.Mutation);

    private static bool HasUndetected(FileResult result) => result.Survived + result.Uncovered + result.Errored > 0;

    private static ToolStopException Refusal(string reason) => new($"cannot retest: {reason}; run scripts/mutation-changed.sh instead");

    private static IEnumerable<string> Result(RetestOf retest, IReadOnlyCollection<string> files)
    {
        yield return string.Create(
            CultureInfo.InvariantCulture,
            $"== a retest, not the scoped run: it rests on the scoped run started {retest.Started:yyyy-MM-dd HH:mm:ss} UTC at {retest.Commit}");
        yield return files.Count == 0 ? "retested no file" : $"retested whole: {string.Join(' ', files)}";
        yield return "nothing else of that run was measured again";
        if (retest.Tests.Count > 0)
            yield return $"left out, changed tests whose subject was not retested: {string.Join(' ', retest.Tests)}";
        if (retest.Support.Count > 0)
            yield return $"left out, changed test support: {string.Join(' ', retest.Support)}; run scripts/mutation-changed.sh before landing";
    }
}
