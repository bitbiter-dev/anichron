using System.Globalization;

namespace Anichron.Tools.Verification;

/// <summary>Every check a change selects: says what it picked, runs them side by side, and ends with the failures.</summary>
/// <param name="table">The checks and areas.</param>
/// <param name="root">The checkout.</param>
/// <param name="changed">The changed files.</param>
/// <param name="runner">Runs the checks.</param>
/// <param name="seams">What the tool runs against.</param>
internal sealed class WholeRun(VerificationTable table, string root, IReadOnlyList<string> changed, CheckRunner runner, ToolSeams seams)
{
    private readonly List<Planned> failed = [];
    private readonly List<Planned> skipped = [];

    /// <summary>Runs the checks and returns 0, or 1 when one failed or a file lies in no area.</summary>
    /// <param name="ct">A signal.</param>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var selection = table.Select(changed);
        var tests = UnitTests.Of(table, root, changed);
        await SayPickedAsync(selection, tests);

        runner.Unknown.AddRange(selection.Unknown);
        var planned = Plan(selection, tests);
        if (planned.Any(check => check.Call.Slot == Slot.Light))
            await runner.KeepWorkPlaceAsync(ct);
        await RunAllAsync(planned, ct);

        if (planned.Count > 0)
            await SayAsync($"{planned.Count - failed.Count - skipped.Count} of {planned.Count} passed");
        if (failed.Count > 0)
            await SayAsync($"failed: {NamesOf(failed)}");
        if (skipped.Count > 0)
            await SayAsync($"skipped: {NamesOf(skipped)}");
        foreach (var file in selection.Unknown)
            await SayAsync($"failed: {file} is in no area of {VerificationTable.File}");
        return failed.Count + selection.Unknown.Count > 0 ? 1 : 0;

        string NamesOf(List<Planned> some) => string.Join(", ", planned.Where(some.Contains).Select(check => check.Name));
    }

    /// <summary>
    /// Starts each check once those it names have ended, and takes the results as they come; it alone prints and records.
    /// How many run at once is the queue's to say. A signal, an exception or the end of
    /// whoever started the run stops the running ones, and it waits for them.
    /// </summary>
    /// <param name="planned">The checks.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">Nobody waits for the run any more.</exception>
    private async Task RunAllAsync(IEnumerable<Planned> planned, CancellationToken ct)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var left = planned.ToList();
        var running = new List<Started>();
        var callerGone = UntilCallerGoneAsync(stop.Token);
        try
        {
            await StartReadyAsync();
            while (running.Count > 0)
            {
                await Task.WhenAny([callerGone, .. running.Select(check => check.Running.UntilEndedAsync())]);
                ct.ThrowIfCancellationRequested();
                if (callerGone.IsCompleted)
                    throw new ToolStopException("the process that started this run has gone, so it stops");
                var ended = running.Find(check => check.Running.HasEnded)!;
                running.Remove(ended);
                await EndAsync(ended);
                await StartReadyAsync();
            }
        }
        finally
        {
            runner.Skipped.AddRange(skipped.Select(check => check.Name));
            await stop.CancelAsync();
            foreach (var check in running)
                await ((Task)runner.EndAsync(check.Running)).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        async Task StartReadyAsync()
        {
            while (left.Find(check => !check.Check.Earlier.Any(IsPending)) is { } ready)
            {
                left.Remove(ready);
                await StartOrSkipAsync(ready);
            }
        }

        bool IsPending(string name) => left.Exists(check => check.Check.Name == name) || running.Exists(check => check.Planned.Check.Name == name);

        async Task StartOrSkipAsync(Planned check)
        {
            if (check.Check.After is { } first && failed.Concat(skipped).Any(other => other.Check.Name == first))
            {
                skipped.Add(check);
                await SayAsync($"skipped {check.Name}: {first} did not pass");
                return;
            }

            var output = new StringWriter();
            running.Add(new Started(check, output, runner.Start(check.Name, check.Call, output, stop.Token)));
        }
    }

    /// <summary>Looks every second whether whoever started the run has gone, and ends once they have.</summary>
    /// <param name="ct">Ends it before.</param>
    private async Task UntilCallerGoneAsync(CancellationToken ct)
    {
        while (!seams.CallerGone())
            await Task.Delay(TimeSpan.FromSeconds(1), seams.Clock, ct);
    }

    /// <summary>Records and prints a check that has ended, in one piece.</summary>
    /// <param name="check">The check.</param>
    private async Task EndAsync(Started check)
    {
        var ended = await runner.EndAsync(check.Running);
        var took = string.Create(CultureInfo.InvariantCulture, $"{ended.Name} ({ended.Seconds} s)");
        await SayAsync(ended.Passed ? $"passed {took}" : $"{seams.Ink.Error("FAILED")} {took}, exit {ended.ExitCode}:\n{check.Output.ToString().TrimEnd()}");
        if (!ended.Passed)
            failed.Add(check.Planned);
    }

    private IReadOnlyList<Planned> Plan(Selection selection, IReadOnlyList<string> tests)
        => [.. selection.Checks.Select(picked => table.Named(picked.Name))
            .SelectMany(check => check.Name == UnitTests.Check
                ? tests.Select(project => new Planned($"{check.Name} {project}", check, CheckCall.Of(check, false, [project], ["--no-build"], root, root)))
                : [new Planned(check.Name, check, CheckCall.Of(check, false, [], [], root, root))])];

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

    /// <summary>A check of the run, or its part for one test project.</summary>
    /// <param name="Name">What the run calls it.</param>
    /// <param name="Check">The check.</param>
    /// <param name="Call">How it is called.</param>
    private sealed record Planned(string Name, Check Check, CheckCall Call);

    /// <summary>A check that was started.</summary>
    /// <param name="Planned">The check.</param>
    /// <param name="Output">What it has printed.</param>
    /// <param name="Running">Its run.</param>
    private sealed record Started(Planned Planned, StringWriter Output, RunningCheck Running);
}
