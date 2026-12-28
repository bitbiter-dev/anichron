using System.Globalization;

namespace Anichron.Tools.Verification;

/// <summary>Every check a change selects: says what it picked, runs each, and ends with the failures.</summary>
/// <param name="table">The checks and areas.</param>
/// <param name="root">The checkout.</param>
/// <param name="changed">The changed files.</param>
/// <param name="runner">Runs the checks.</param>
/// <param name="seams">What the tool runs against.</param>
internal sealed class WholeRun(VerificationTable table, string root, IReadOnlyList<string> changed, CheckRunner runner, ToolSeams seams)
{
    /// <summary>Runs the checks, those without a slot first, and returns 0, or 1 when one failed or a file lies in no area.</summary>
    /// <param name="ct">A signal.</param>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var selection = table.Select(changed);
        var tests = UnitTests.Of(table, root, changed);
        await SayPickedAsync(selection, tests);

        var failed = new List<string>();
        runner.Unknown.AddRange(selection.Unknown);
        var planned = Plan(selection, tests);
        foreach (var (name, check, call) in planned)
        {
            if (check.After is { } first && failed.Contains(first))
            {
                runner.Skipped.Add(name);
                await SayAsync($"skipped {name}: {first} failed");
                continue;
            }

            await using var output = new StringWriter();
            var ended = await runner.CheckAsync(name, call, output, ct);
            var took = string.Create(CultureInfo.InvariantCulture, $"{name} ({ended.Seconds} s)");
            await SayAsync(ended.Passed ? $"passed {took}" : $"{seams.Ink.Error("FAILED")} {took}, exit {ended.ExitCode}:\n{output.ToString().TrimEnd()}");
            if (!ended.Passed)
                failed.Add(name);
        }

        if (planned.Count > 0)
            await SayAsync($"{planned.Count - failed.Count - runner.Skipped.Count} of {planned.Count} passed");
        if (failed.Count > 0)
            await SayAsync($"failed: {string.Join(", ", failed)}");
        if (runner.Skipped.Count > 0)
            await SayAsync($"skipped: {string.Join(", ", runner.Skipped)}");
        foreach (var file in selection.Unknown)
            await SayAsync($"failed: {file} is in no area of {VerificationTable.File}");
        return failed.Count + selection.Unknown.Count > 0 ? 1 : 0;
    }

    private IReadOnlyList<(string Name, Check Check, CheckCall Call)> Plan(Selection selection, IReadOnlyList<string> tests)
        => [.. selection.Checks.Select(picked => table.Named(picked.Name))
            .SelectMany(check => check.Name == UnitTests.Check
                ? tests.Select(project => ($"{check.Name} {project}", check, CheckCall.Of(check, false, [project], ["--no-build"], root, root)))
                : [(check.Name, check, CheckCall.Of(check, false, [], [], root, root))])
            .OrderBy(planned => planned.check is { Slot: Slot.None, After: null } ? 0 : 1)];

    private async Task SayPickedAsync(Selection selection, IReadOnlyList<string> tests)
    {
        if (selection.Checks.Count + selection.Unknown.Count == 0)
            await SayAsync("nothing to check");
        foreach (var picked in selection.Checks)
            await SayAsync($"{picked.Name}{(picked.Name == UnitTests.Check ? $" {string.Join(", ", tests)}" : "")}: {string.Join(", ", picked.Areas)}");
        var mentions = selection.Mentions.ToDictionary(picked => picked.Name, picked => string.Join(", ", picked.Areas));
        if (UnitTests.ReachIntegration(root, changed))
            mentions.TryAdd(UnitTests.Integration, "code its tests reach");
        foreach (var (name, areas) in mentions)
            await SayAsync($"not run: {name} ({areas}); CI runs it, and scripts/verify.sh {name} does here");
    }

    private Task SayAsync(string line) => seams.Output.WriteLineAsync(line);
}
