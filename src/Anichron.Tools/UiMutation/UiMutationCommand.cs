using System.Globalization;
using System.Text.Json.Nodes;

namespace Anichron.Tools.UiMutation;

/// <summary>The collaborators the UI mutation commands run against.</summary>
/// <param name="Repository">The checkout.</param>
/// <param name="Actions">GitHub Actions.</param>
/// <param name="Scripts">The repository's scripts.</param>
internal sealed record UiMutationSeams(IRepository Repository, IActions Actions, IUiScripts Scripts);

/// <summary>
/// The <c>ui-mutation</c> tool: the UI mutation runs' planning, seeding, recording, merging and promotion. Its callers
/// are <c>scripts/ui-mutation-changed.sh</c> and <c>scripts/ui-mutation-shard.sh</c>, whose headers describe theirs, and
/// <c>.github/workflows/ui-mutation-split.yml</c>; <see cref="Planner"/>, <see cref="ShardMerge"/> and
/// <see cref="Promoter"/> describe the rest.
/// </summary>
internal static class UiMutationCommand
{
    private const string usage =
        "usage: ui-mutation artifacts|setup|fingerprint|changed|changed-ran|shard|shard-ran|plan|merge|gate|promote [<argument>...]";

    /// <summary>Runs the command <paramref name="arguments"/> names, and returns its exit code.</summary>
    /// <param name="arguments">The command, then its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="output">Its standard output.</param>
    /// <param name="log">Its messages.</param>
    public static async Task<int> RunAsync(IReadOnlyList<string> arguments, UiMutationSeams seams, TextWriter output, TextWriter log)
    {
        try
        {
            var paths = new UiPaths(await seams.Repository.RootAsync());
            var seeder = new Seeder(seams.Repository, seams.Actions, paths);
            var measurement = new Measurement(seams.Repository, seeder, paths);
            var rest = arguments.Skip(1).ToList();
            return arguments switch
            {
                ["artifacts", ..] => await ArtifactsAsync(Options.Parse(rest, []), seams.Repository, output),
                ["setup"] => await LinesAsync(output, MeasurementSetup.Describe()),
                ["fingerprint"] => await LinesAsync(output, await new MeasurementSetup(seams.Repository).FingerprintAsync("HEAD")),
                ["changed", ..] => await ChangedAsync(Options.Parse(rest, Options.Changed), measurement, output, log),
                ["changed-ran", var status, ..]
                    => await ChangedRanAsync(Status(status), Options.Parse(rest[1..], Options.Changed), measurement),
                ["shard", var shard, var plan] => await ShardAsync(shard, Path.GetFullPath(plan), paths, seams.Scripts, measurement, output, log),
                ["shard-ran", var status, ..] => await ShardRanAsync(Status(status), measurement, log),
                ["plan", ..] => await PlanAsync(
                    Options.Parse(rest, ["--base", Options.PlanArgument]), new Planner(seams.Repository, seams.Scripts, seeder, measurement, paths), output),
                ["merge", var plan, var shards, var into] => await MergeAsync(plan, shards, into, output),
                ["gate", var report] => await GateAsync(Path.GetFullPath(report), paths, seams.Scripts, output, log),
                ["promote"] => await PromoteAsync(new Promoter(seams.Repository, seams.Actions, seeder, paths), output, log),
                _ => throw new UiMutationStopException(usage, 2),
            };
        }
        catch (UiMutationStopException stop)
        {
            await log.WriteLineAsync(stop.Message);
            return stop.ExitCode;
        }
    }

    private static async Task<int> LinesAsync(TextWriter output, params IEnumerable<string> lines)
    {
        foreach (var line in lines)
            await output.WriteLineAsync(line);
        return 0;
    }

    private static async Task<int> ArtifactsAsync(Options options, IRepository repository, TextWriter output)
        => await LinesAsync(output, ArtifactNames.Lines(await repository.HeadTreeAsync(), options.PullRequest));

    private static async Task<int> ChangedAsync(Options options, Measurement measurement, TextWriter output, TextWriter log)
    {
        if (!options.All)
        {
            var mergeBase = await measurement.MergeBaseAsync(options.Base);
            if ((await measurement.UiChangedSinceAsync(mergeBase)).Count == 0)
                return await LinesAsync(log, $"nothing changed under {UiPaths.UiDirectory} since {options.Base}; nothing to mutate");
            await measurement.NoteDriftAsync(await measurement.SeedAsync(options.PullRequest, log), log);
        }

        var arguments = StrykerArguments.Changed(options.All);
        if (options.Print)
            return await LinesAsync(output, arguments);
        return await PrintRunAsync(measurement, arguments, output);
    }

    private static async Task<int> ChangedRanAsync(int status, Options options, Measurement measurement)
    {
        if (measurement.Baseline.WrittenSincePinned)
            await measurement.RecordAsync(options.All);
        else if (options.PullRequest is not null)
            measurement.Baseline.Discard();
        return status;
    }

    private static async Task<int> ShardAsync(
        string shard, string plan, UiPaths paths, IUiScripts scripts, Measurement measurement, TextWriter output, TextWriter log)
    {
        var (checkedPlan, number) = await ShardPlan.CheckAsync(plan, shard, paths, scripts);
        if (checkedPlan.Full)
            measurement.Baseline.Discard();
        await measurement.NoteDriftAsync(await measurement.KnownCommitAsync(), log);
        return await PrintRunAsync(measurement, StrykerArguments.Shard(checkedPlan, number), output);
    }

    private static async Task<int> ShardRanAsync(int status, Measurement measurement, TextWriter log)
    {
        if (measurement.Baseline.WrittenSincePinned)
            await measurement.RecordAsync(everyMutant: false);
        else
            measurement.Baseline.Discard();
        if (!measurement.Baseline.Exists || status == 0)
            return status;
        await log.WriteLineAsync($"Stryker exited {status}; the merge of the shards decides the gate");
        return 0;
    }

    private static Task<int> PrintRunAsync(Measurement measurement, IReadOnlyList<string> arguments, TextWriter output)
    {
        measurement.Baseline.Pin();
        return LinesAsync(output, ["run", .. arguments]);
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

    private static async Task<int> GateAsync(string report, UiPaths paths, IUiScripts scripts, TextWriter output, TextWriter log)
    {
        var tally = await scripts.TallyAsync(paths, report);
        if (tally.Refusal is not null)
            throw new UiMutationStopException(tally.Refusal);
        if (JsonNode.Parse(await File.ReadAllTextAsync(report))?["thresholds"]?["break"] is not JsonValue floor)
            throw new UiMutationStopException($"{report} has no thresholds.break");
        await output.WriteLineAsync($"UI mutation score: {tally.Score}% ({tally.Detected} of {tally.Total} detected)");
        if (double.Parse(tally.Score, CultureInfo.InvariantCulture) >= floor.GetValue<double>())
            return 0;
        await log.WriteLineAsync($"below the break threshold, {floor.ToJsonString()}%");
        return 1;
    }

    private static async Task<int> PromoteAsync(Promoter promoter, TextWriter output, TextWriter log)
    {
        await promoter.PromoteAsync(output, log);
        return 0;
    }

    private static int Status(string text)
        => int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var status)
            ? status
            : throw new UiMutationStopException($"a status is a number: {text}", 2);

    /// <summary>The options the commands share.</summary>
    /// <param name="Base">The ref whose merge-base the run starts from.</param>
    /// <param name="PullRequest">The pull request, or <c>null</c> for none or 0.</param>
    /// <param name="Full">Whether <c>--pr 0</c> asked for a full sweep.</param>
    /// <param name="All">Whether every mutant runs.</param>
    /// <param name="Print">Whether only the Stryker arguments are printed.</param>
    /// <param name="Plan">The one other argument, a plan's path.</param>
    private sealed record Options(string Base, int? PullRequest, bool Full, bool All, bool Print, string? Plan)
    {
        public const string PlanArgument = "<plan>";

        public static IReadOnlyList<string> Changed => ["--base", "--all", "--print"];

        /// <summary>Reads <paramref name="arguments"/>, refusing any but <paramref name="allowed"/>.</summary>
        /// <param name="arguments">The command's arguments.</param>
        /// <param name="allowed">The options it takes besides <c>--pr</c>, which all take, and <see cref="PlanArgument"/> when it takes a plan.</param>
        /// <exception cref="UiMutationStopException">A usage error.</exception>
        public static Options Parse(IReadOnlyList<string> arguments, IReadOnlyList<string> allowed)
        {
            var takesPlan = allowed.Contains(PlanArgument);
            var options = new Options("origin/master", null, false, false, false, null);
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
                    _ when argument.StartsWith('-') || !takesPlan => throw new UiMutationStopException($"unknown argument: {argument}", 2),
                    _ when options.Plan is not null => throw new UiMutationStopException($"one plan only: {argument}", 2),
                    _ => options with { Plan = argument },
                };
            }

            return !takesPlan || options.Plan is not null
                ? options
                : throw new UiMutationStopException("usage: scripts/tools.sh ui-mutation plan [--base <ref>] [--pr <number>] <plan>", 2);
        }

        private static Options WithPullRequest(Options options, string pr)
        {
            if (!int.TryParse(pr, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                throw new UiMutationStopException($"--pr takes a number: {pr}", 2);
            return options with { PullRequest = number == 0 ? null : number, Full = number == 0 };
        }

        private static string Value(Queue<string> arguments, string missing)
            => arguments.TryDequeue(out var value) ? value : throw new UiMutationStopException(missing, 2);
    }
}
