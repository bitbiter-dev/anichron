using Anichron.Tools.Processes;
using Anichron.Tools.Stryker;
using Anichron.Tools.Stryker.Runs;
using System.Globalization;
using System.Text.Json.Nodes;

namespace Anichron.Tools.UiMutation;

/// <summary>The collaborators the UI mutation commands run against.</summary>
/// <param name="Repository">The checkout.</param>
/// <param name="Actions">GitHub Actions.</param>
/// <param name="Scripts">The repository's scripts.</param>
/// <param name="Recorder">Records a <c>changed</c> run.</param>
/// <param name="Expect">Keeps the turns of a <c>changed</c> run's passes together.</param>
internal sealed record UiMutationSeams(IRepository Repository, IActions Actions, IUiScripts Scripts, RunRecorder Recorder, ExpectTurns Expect);

/// <summary>
/// The <c>ui-mutation</c> tool, the one door to the UI mutation runs (<c>scripts/tools.sh ui-mutation</c>; a local run
/// through <c>scripts/ui-mutation-changed.sh</c>): planning, seeding, running StrykerJS, recording, merging and
/// promotion. <see cref="Planner"/>, <see cref="ShardPlan"/>, <see cref="Measurement"/>, <see cref="ShardMerge"/> and
/// <see cref="Promoter"/> describe each step.
/// </summary>
internal static class UiMutationCommand
{
    private const string usage =
        "usage: ui-mutation artifacts|setup|fingerprint|changed|shard|plan|merge|gate|red|promote [<argument>...]";

    /// <summary>Runs the command <paramref name="arguments"/> names, and returns its exit code.</summary>
    /// <param name="arguments">The command, then its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="output">Its standard output.</param>
    /// <param name="log">Its messages.</param>
    /// <param name="ct">Kills a StrykerJS run.</param>
    /// <exception cref="ToolStopException">A refusal, or a usage error (exit 2).</exception>
    public static async Task<int> RunAsync(
        IReadOnlyList<string> arguments, UiMutationSeams seams, TextWriter output, TextWriter log, CancellationToken ct)
    {
        var paths = new UiPaths(await seams.Repository.TopLevelAsync(ct));
        var setup = new MeasurementSetup(seams.Repository, ct);
        var seeder = new Seeder(seams.Repository, seams.Actions, setup, paths, ct);
        var measurement = new Measurement(seams.Repository, seeder, setup, paths, ct);
        var rest = arguments.Skip(1).ToList();
        var stryker = new Run(seams.Scripts, paths, measurement, seams.Recorder, output, log, ct);
        return arguments switch
        {
            ["artifacts", ..] => await ArtifactsAsync(Options.Parse(rest, []), seams.Repository, output, ct),
            ["setup"] => await Lines.WriteAsync(output, MeasurementSetup.Describe()),
            ["fingerprint"] => await Lines.WriteAsync(output, await setup.FingerprintAsync("HEAD")),
            ["changed", ..] => await ChangedAsync(Options.Parse(rest, Options.Changed), stryker, seams, output, log, ct),
            ["shard", var shard, var plan] => await ShardAsync(shard, Path.GetFullPath(plan), stryker, log, ct),
            ["plan", ..] => await PlanAsync(
                Options.Parse(rest, ["--base", Options.PlanArgument]), new Planner(seams.Repository, seams.Scripts, seeder, measurement, paths, ct), output),
            ["merge", var plan, var shards, var into] => await MergeAsync(plan, shards, into, output),
            ["gate", var report] => await GateAsync(Path.GetFullPath(report), output, log),
            ["red", var report] => await RedAsync(Path.GetFullPath(report), output),
            ["promote"] => await PromoteAsync(new Promoter(seams.Repository, seams.Actions, seeder, setup, paths, ct), output, log),
            _ => throw new ToolStopException(usage, 2),
        };
    }

    private static async Task<int> ArtifactsAsync(Options options, IRepository repository, TextWriter output, CancellationToken ct)
        => await Lines.WriteAsync(output, ArtifactNames.Lines(await repository.HeadTreeAsync(ct), options.PullRequest));

    private static async Task<int> ChangedAsync(Options options, Run stryker, UiMutationSeams seams, TextWriter output, TextWriter log, CancellationToken ct)
    {
        var measurement = stryker.Measurement;
        var pass = stryker.Pass with { Whole = MutationStep.AskedForAll };
        if (!options.All)
        {
            var changed = await measurement.UiChangedSinceAsync(await measurement.MergeBaseAsync(options.Base));
            pass = stryker.Pass with { Files = [.. changed.Select(UiPaths.InCheckout)] };
            if (changed.Count == 0 && !options.Red)
                return await Lines.WriteAsync(log, $"nothing changed under {UiPaths.UiDirectory} since {options.Base}; nothing to mutate");
            await measurement.NoteDriftAsync(await measurement.SeedAsync(options.PullRequest, log), log);
            if (!measurement.Baseline.Exists)
                pass = stryker.Pass with { Whole = MutationStep.NoBaseline };
        }

        var arguments = StrykerArguments.Changed(options.All);
        if (options.Print)
            return await Lines.WriteAsync(output, arguments);
        return await seams.Expect(token => seams.Recorder.RunAsync(() => MeasureChangedAsync(options, stryker, arguments, pass, log), token), ct);
    }

    private static async Task<int> MeasureChangedAsync(
        Options options, Run stryker, IReadOnlyList<string> arguments, RecordedStep pass, TextWriter log)
    {
        var measurement = stryker.Measurement;
        KillerHints.Write(measurement.Baseline, stryker.Paths);
        var status = await stryker.MeasureAsync(arguments, _ => true, pass);
        if (!measurement.Baseline.WrittenSincePinned)
        {
            if (options.PullRequest is not null || options.Red)
                measurement.Baseline.Discard();
            return status == 0 && options.Red ? 1 : status;
        }

        await stryker.TallyHintsAsync(_ => true);
        await measurement.RecordAsync(options.All);
        var report = StrykerReport.Read(measurement.Baseline.Report);
        if (options.Red)
            return await JudgeRedAsync(report, status, log);
        if (WallClockTimeout.In(report) is not [_, ..] remaining)
            return status;
        await log.WriteLineAsync($"wall-clock timeouts remain, not detected: {WallClockTimeout.Names(remaining)}");
        return status != 0 ? status : 1;
    }

    /// <summary>
    /// The exit code of a run from the red baseline: <paramref name="status"/> when nothing is left undetected, else a
    /// failure, each undetected mutant named.
    /// </summary>
    /// <param name="report">The run's report.</param>
    /// <param name="status">StrykerJS's exit code.</param>
    /// <param name="log">Where it names them.</param>
    /// <exception cref="ToolStopException">The run did not finish, or measured nothing.</exception>
    private static async Task<int> JudgeRedAsync(StrykerReport report, int status, TextWriter log)
    {
        if (Undetected.In(report) is [_, ..] undetected)
        {
            await log.WriteLineAsync($"mutants left undetected:\n{Undetected.Names(undetected)}");
            return status != 0 ? status : 1;
        }

        _ = Tally.Of(report);
        return status;
    }

    private static async Task<int> ShardAsync(string shard, string plan, Run stryker, TextWriter log, CancellationToken ct)
    {
        var measurement = stryker.Measurement;
        var (checkedPlan, number) = await ShardPlan.CheckAsync(plan, shard, stryker.Paths, stryker.Scripts, ct);
        checkedPlan.Unpack(plan, stryker.Paths.Root);
        if (checkedPlan.Full)
            measurement.Baseline.Discard();
        await measurement.NoteDriftAsync(await measurement.KnownCommitAsync(), log);
        var status = await stryker.MeasureAsync(
            StrykerArguments.Shard(checkedPlan, number), file => checkedPlan.Owns(number, file), stryker.Pass);
        measurement.Baseline.RecordReTests(stryker.ReTests);
        if (measurement.Baseline.WrittenSincePinned)
        {
            await stryker.TallyHintsAsync(file => checkedPlan.Owns(number, file));
            await measurement.RecordAsync(everyMutant: false);
        }
        else
        {
            measurement.Baseline.Discard();
        }

        if (!measurement.Baseline.Exists || status == 0)
            return status;
        await log.WriteLineAsync($"Stryker exited {status}; the merge of the shards decides the gate".AsMemory(), CancellationToken.None);
        return 0;
    }

    private static async Task<int> PlanAsync(Options options, Planner planner, TextWriter output)
    {
        await planner.PlanAsync(options.Base, options.Full ? 0 : options.PullRequest, Path.GetFullPath(options.Plan!), output);
        return 0;
    }

    private static async Task<int> MergeAsync(string plan, string shards, string into, TextWriter output)
    {
        await ShardMerge.MergeAsync(Path.GetFullPath(plan), Path.GetFullPath(shards), Path.GetFullPath(into), output);
        return 0;
    }

    private static async Task<int> GateAsync(string report, TextWriter output, TextWriter log)
    {
        var read = StrykerReport.Read(report);
        var measured = Tally.Of(read);
        var remaining = WallClockTimeout.In(read);
        var tally = measured with { Detected = measured.Detected - remaining.Count };
        if (read.Json["thresholds"]?["break"] is not JsonValue floor)
            throw new ToolStopException($"{report} has no thresholds.break");
        if (remaining.Count > 0)
            await log.WriteLineAsync($"wall-clock timeouts, counted as not detected: {WallClockTimeout.Names(remaining)}");
        await output.WriteLineAsync($"UI mutation score: {tally.ScoreText}% ({tally.Detected} of {tally.Total} detected)");
        if (tally.Score >= floor.GetValue<double>())
            return 0;
        await log.WriteLineAsync($"below the break threshold, {floor.ToJsonString()}%");
        return 1;
    }

    private static Task<int> RedAsync(string report, TextWriter output)
        => Lines.WriteAsync(output, $"red={(File.Exists(report) && Undetected.IsRedBaseline(StrykerReport.Read(report)) ? "true" : "false")}");

    private static async Task<int> PromoteAsync(Promoter promoter, TextWriter output, TextWriter log)
    {
        await promoter.PromoteAsync(output, log);
        return 0;
    }

    /// <summary>A StrykerJS run, which pins the baseline before each pass so that what it writes is seen.</summary>
    /// <param name="scripts">Runs StrykerJS.</param>
    /// <param name="paths">The checkout.</param>
    /// <param name="measurement">The baseline it measures.</param>
    /// <param name="recorder">Records each pass of a recorded run.</param>
    /// <param name="output">Where StrykerJS's output goes when no run is recorded.</param>
    /// <param name="log">Where it names the re-run and a failed initial test run.</param>
    /// <param name="ct">Kills the run.</param>
    private sealed class Run(
        IUiScripts scripts, UiPaths paths, Measurement measurement, RunRecorder recorder, TextWriter output, TextWriter log, CancellationToken ct)
    {
        public IUiScripts Scripts => scripts;

        public UiPaths Paths => paths;

        public Measurement Measurement => measurement;

        /// <summary>The mutants re-tested, by the last count a pass logged; <c>null</c> when none did.</summary>
        public int? ReTests { get; private set; }

        /// <summary>A pass as the recorder takes it, its scope left out.</summary>
        public RecordedStep Pass => new(UiPaths.Project, MutationStep.Mutation, StrykerLog.Phases)
        {
            Inputs = () => [UiPaths.UiDirectory],
            Results = () => () => Results((_, _) => true),
        };

        private IReadOnlyList<FileResult> Results(Func<string, JsonNode, bool> mutated)
            => measurement.Baseline.WrittenSincePinned
                ? FileResult.Of(
                    StrykerReport.Read(measurement.Baseline.Report),
                    UiPaths.InCheckout,
                    (file, mutant) => HasResultOfThisRun(mutant) && mutated(file, mutant))
                : [];

        /// <summary>Whether <paramref name="mutant"/> counts for this run: re-tested, or of a status StrykerJS gives no <c>duration</c>.</summary>
        /// <param name="mutant">A mutant's object.</param>
        private static bool HasResultOfThisRun(JsonNode mutant)
        {
            var status = StrykerReport.Status(mutant);
            return KillerHints.IsRetested(mutant) || Tally.IsUncovered(status) || Tally.IsErrored(status) || Tally.IsPending(status);
        }

        /// <summary>
        /// Runs StrykerJS with <paramref name="arguments"/>, then re-runs once the wall-clock timeouts the report holds
        /// in the files <paramref name="owns"/> takes (<see cref="StrykerArguments.Rerun"/>), those reused from the
        /// baseline included. The re-run's report replaces the first, under the first's config. The first stays, the
        /// file rewritten, when the re-run writes none or other mutants than the first's: its wall-clock timeouts
        /// then remain.
        /// The first pass's exit code, or the re-run's when the first passed.
        /// </summary>
        /// <param name="arguments">The first pass's arguments.</param>
        /// <param name="owns">Whether the run owns a file's results.</param>
        /// <param name="pass">The first pass, as its record keeps it.</param>
        public async Task<int> MeasureAsync(IReadOnlyList<string> arguments, Func<string, bool> owns, RecordedStep pass)
        {
            var status = await PassAsync(arguments, pass);
            if (!measurement.Baseline.WrittenSincePinned)
                return status;
            var first = StrykerReport.Read(measurement.Baseline.Report);
            if (WallClockTimeout.In(first, owns) is not [_, ..] timeouts)
                return status;

            await log.WriteLineAsync($"re-running the wall-clock timeouts once: {WallClockTimeout.Names(timeouts)}");
            var rerun = await PassAsync(
                StrykerArguments.Rerun(timeouts),
                Pass with
                {
                    Kind = MutationStep.Rerun,
                    Files = [.. timeouts.Select(timeout => UiPaths.InCheckout(timeout.Span))],
                    Results = () => () => Results((file, mutant) => timeouts.Any(timeout => timeout.Covers(file, mutant))),
                });
            var report = StrykerReport.Read(measurement.Baseline.Report);
            var whole = Mutants(report).SetEquals(Mutants(first));
            var kept = whole ? report.Json : first.Json;
            kept["config"] = first.Json["config"]?.DeepClone();
            await File.WriteAllTextAsync(measurement.Baseline.Report, kept.ToJsonString(), CancellationToken.None);
            if (!whole)
                await log.WriteLineAsync("the re-run's report holds other mutants than the first's; the first is kept");
            return status != 0 ? status : rerun;
        }

        /// <summary>
        /// Says how many hinted mutants the run re-tested in the files <paramref name="owns"/> takes their hinted test
        /// alone killed, when it re-tested any.
        /// </summary>
        /// <param name="owns">Whether the run owns a file's results.</param>
        public async Task TallyHintsAsync(Func<string, bool> owns)
        {
            if (KillerHints.Tally(measurement.Baseline.Report, paths, owns) is { } tally)
                await log.WriteLineAsync(tally);
        }

        private static HashSet<string> Mutants(StrykerReport report)
            => report.Files
                .SelectMany(file => StrykerReport.Mutants(file.Value)
                    .Select(mutant => $"{file.Key} {mutant["mutatorName"]} {mutant["replacement"]} {mutant["location"]?.ToJsonString()}"))
                .ToHashSet(StringComparer.Ordinal);

        private async Task<int> PassAsync(IReadOnlyList<string> arguments, RecordedStep pass)
        {
            measurement.Baseline.Pin();
            var seed = Random.Shared.Next();
            await using var logged = new StringWriter();
            InitialRunFailure? Failure() => StrykerLog.FailureOfInitialRun(logged.ToString(), seed);
            var status = await recorder.StepAsync(
                pass with { InitialRunFailure = Failure },
                shown => scripts.StrykerAsync(paths, pass.Turn, arguments, new TeeWriter(shown ?? output, logged), seed, ct),
                ct);
            ReTests = StrykerLog.ReTests(logged.ToString()) ?? ReTests;
            if (Failure() is { } failure)
                await log.WriteLineAsync($"the initial test run failed: {string.Join("; ", [failure.Kind, .. failure.Tests])}; shuffle seed: {failure.Seed}");
            return status;
        }
    }

    /// <summary>The options the commands share.</summary>
    /// <param name="Base">The ref whose merge-base the run starts from.</param>
    /// <param name="PullRequest">The pull request, or <c>null</c> for none or 0.</param>
    /// <param name="Full">Whether <c>--pr 0</c> asked for a full sweep.</param>
    /// <param name="All">Whether every mutant runs.</param>
    /// <param name="Print">Whether only the Stryker arguments are printed.</param>
    /// <param name="Red">Whether the run starts from the red baseline <c>promote</c> placed: it always runs, and passes only with nothing undetected.</param>
    /// <param name="Plan">The one other argument, a plan's path.</param>
    private sealed record Options(string Base, int? PullRequest, bool Full, bool All, bool Print, bool Red, string? Plan)
    {
        public const string PlanArgument = "<plan>";

        public static IReadOnlyList<string> Changed => ["--base", "--all", "--print", "--red"];

        /// <summary>Reads <paramref name="arguments"/>, refusing any but <paramref name="allowed"/>.</summary>
        /// <param name="arguments">The command's arguments.</param>
        /// <param name="allowed">The options it takes besides <c>--pr</c>, which all take, and <see cref="PlanArgument"/> when it takes a plan.</param>
        /// <exception cref="ToolStopException">A usage error.</exception>
        public static Options Parse(IReadOnlyList<string> arguments, IReadOnlyList<string> allowed)
        {
            var takesPlan = allowed.Contains(PlanArgument);
            var options = new Options("origin/master", null, false, false, false, false, null);
            var queue = new Queue<string>(arguments);
            while (queue.TryDequeue(out var argument))
            {
                var known = allowed.Contains(argument);
                options = argument switch
                {
                    "--base" when known => options with { Base = Value(queue, "--base needs a ref") },
                    "--pr" => WithPullRequest(options, Value(queue, "--pr needs a number")),
                    "--all" when known => options with { All = true },
                    "--print" when known => options with { Print = true },
                    "--red" when known => options with { Red = true },
                    _ when argument.StartsWith('-') || !takesPlan => throw new ToolStopException($"unknown argument: {argument}", 2),
                    _ when options.Plan is not null => throw new ToolStopException($"one plan only: {argument}", 2),
                    _ => options with { Plan = argument },
                };
            }

            return !takesPlan || options.Plan is not null
                ? options
                : throw new ToolStopException("usage: scripts/tools.sh ui-mutation plan [--base <ref>] [--pr <number>] <plan>", 2);
        }

        private static Options WithPullRequest(Options options, string pr)
        {
            if (!int.TryParse(pr, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                throw new ToolStopException($"--pr takes a number: {pr}", 2);
            return options with { PullRequest = number == 0 ? null : number, Full = number == 0 };
        }

        private static string Value(Queue<string> arguments, string missing)
            => arguments.TryDequeue(out var value) ? value : throw new ToolStopException(missing, 2);
    }
}
