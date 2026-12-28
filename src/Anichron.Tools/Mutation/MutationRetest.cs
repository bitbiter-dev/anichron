using Anichron.Tools.Stryker.Runs;
using System.Globalization;

namespace Anichron.Tools.Mutation;

/// <summary>
/// <c>scripts/mutation-changed.sh --retest</c>: retests whole each file in which an earlier run left a mutant
/// undetected, each source file changed since and each whose kills a test support file changed since can weaken, and
/// says what it left out.
/// </summary>
/// <remarks>
/// <para>
/// The earlier run is the branch's newest recorded one that measured what it planned (<see cref="Measured"/>) from this
/// run's merge-base, at a commit that still exists. It may be a retest itself. An older one is sound too: more has
/// changed since. Without one the retest refuses.
/// </para>
/// <para>
/// Changed since is what differs now from that run's commit, and what differed from it while the run went on, among the
/// files every target project's run is built from (<see cref="SweepPlan.Compared"/>). What each changed file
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
        var recorded = new RunStore(await checkout.CommonDirectoryAsync(ct)).Read().Runs;
        var earlier = await EarlierAsync(recorded, mergeBase, ct);
        var targets = await scripts.ListedAsync(root, ct);
        IReadOnlyList<string> folders = [.. targets.Select(MutationSetup.FolderOf)];

        var changed = await git.ChangedAsync(earlier.Commit, setup.InputsOf(src, folders), deleted: true, ct);
        var undetected = earlier.Steps.SelectMany(step => step.Results).Where(result => result.HasUndetected).Select(result => result.File);
        var onBranch = await git.ChangedAsync(mergeBase, [$"{MutationOptions.Src}*.cs"], deleted: true, ct);
        var scope = RetestScope.Of(
            root,
            setup,
            folders,
            [.. changed, .. earlier.Steps.SelectMany(step => step.Uncommitted!), .. undetected],
            earlier.Retest?.Tests ?? [],
            onBranch,
            new SupportNarrowing(root, recorded));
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
        var tested = folders
            .Where(folder => scope.Tested.Contains(folder) || sweeps.Exists(sweep => sweep.Folder == folder))
            .ToList();
        var retested = scope.Files.Count == 0 ? "retested no file" : $"retested whole: {string.Join(' ', scope.Files)}";
        if (tested.Count == 0)
            return await Lines.WriteAsync(output, Result(retest, retested, scope.Narrowings));

        var outcome = await runner.RunAsync(new SweepPlan(root, setup, folders, sweeps, tested, mergeBase, retest), ct);
        await Lines.WriteAsync(output, Result(retest, outcome.Mutated ? retested : "retested no file: unit tests failed", scope.Narrowings));
        return outcome.ExitCode;
    }

    private async Task<MutationRun> EarlierAsync(IReadOnlyList<MutationRun> recorded, string mergeBase, CancellationToken ct)
    {
        var branch = await checkout.BranchAsync(ct) ?? throw Refusal("a detached HEAD has no branch to find an earlier run of");
        foreach (var run in recorded.Reverse().Where(run => run.Stack == MutationRun.Backend && run.Branch == branch && run.MergeBase == mergeBase && Measured(run)))
        {
            if (await git.HasCommitAsync(run.Commit, ct))
                return run;
        }

        throw Refusal($"no usable earlier run of {branch} from this merge-base is recorded");
    }

    /// <summary>
    /// Whether <paramref name="run"/> ended with a result for every mutant it planned: each planned Stryker run ran, and
    /// passed or left a mutant undetected, which explains its failure. One whose unit tests failed ran no Stryker.
    /// </summary>
    /// <param name="run">A recorded run.</param>
    private static bool Measured(MutationRun run)
    {
        var swept = run.Steps.Where(step => step.Kind == MutationStep.Mutation).Select(step => step.Project).ToList();
        return run.ExitCode is not null
            && swept.Count > 0
            && run.Planned?.SequenceEqual(swept) == true
            && run.Steps.All(step => step.Uncommitted is not null && (step.ExitCode == 0 || step.Results.Any(result => result.HasUndetected)));
    }

    private static ToolStopException Refusal(string reason) => new($"cannot retest: {reason}; run scripts/mutation-changed.sh instead");

    private static IEnumerable<string> Result(RetestOf retest, string retested, IEnumerable<Narrowed> narrowings)
    {
        yield return string.Create(
            CultureInfo.InvariantCulture,
            $"== a retest, not the scoped run: it rests on the scoped run started {retest.Started:yyyy-MM-dd HH:mm:ss} UTC at {retest.Commit}");
        yield return retested;
        foreach (var line in narrowings.SelectMany(narrowing => narrowing.Lines()))
            yield return line;
        yield return "nothing else of that run was measured again";
        if (retest.Tests.Count > 0)
            yield return $"left out, changed tests whose subject was not retested: {string.Join(' ', retest.Tests)}";
        if (retest.Support.Count > 0)
            yield return $"left out, changed test support: {string.Join(' ', retest.Support)}; run scripts/mutation-changed.sh before landing";
    }
}
