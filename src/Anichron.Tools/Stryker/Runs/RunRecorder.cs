using Anichron.Tools.Processes;

namespace Anichron.Tools.Stryker.Runs;

/// <summary>
/// Records a local mutation run in <see cref="RunStore"/>, after each step, and prints its <see cref="Breakdown"/> at
/// the end. It never changes what a run does or returns: what cannot be recorded is said. CI's runs are not recorded.
/// </summary>
/// <param name="stack">The run's <see cref="MutationRun.Stack"/>.</param>
/// <param name="git">The checkout.</param>
/// <param name="seams">What the tool runs against.</param>
/// <param name="processorTime">The processor time of the processes this one started (<see cref="ChildProcesses.ProcessorTime"/>).</param>
internal sealed class RunRecorder(string stack, IRunGit git, ToolSeams seams, Func<TimeSpan> processorTime)
{
    private Recording? recording;

    private static TimeSpan SampleInterval => TimeSpan.FromSeconds(15);

    /// <summary>Runs <paramref name="run"/>, whose steps go through <see cref="StepAsync"/>, and returns its exit code.</summary>
    /// <param name="run">The run.</param>
    /// <param name="ct">A signal.</param>
    public Task<int> RunAsync(Func<Task<int>> run, CancellationToken ct) => RunAsync(null, null, null, run, ct);

    /// <summary>As the other, for a run planned from a merge-base.</summary>
    /// <param name="mergeBase">Its <see cref="MutationRun.MergeBase"/>.</param>
    /// <param name="retest">Its <see cref="MutationRun.Retest"/>.</param>
    /// <param name="planned">Its <see cref="MutationRun.Planned"/>.</param>
    /// <param name="run">The run.</param>
    /// <param name="ct">A signal.</param>
    public async Task<int> RunAsync(
        string? mergeBase, RetestOf? retest, IReadOnlyList<string>? planned, Func<Task<int>> run, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(seams.Environment("CI")) || await TryAsync(() => OpenAsync(mergeBase, retest, planned, ct)) is not { } opened)
            return await run();

        recording = opened;
        int? exitCode = null;
        try
        {
            return await EndAsync(run, code => exitCode = code, ct);
        }
        finally
        {
            await SaveAsync(opened, opened.Run with { ExitCode = exitCode });
            await Lines.WriteAsync(seams.Output, Breakdown.Of(opened.Run));
        }
    }

    /// <summary>
    /// Runs <paramref name="command"/> as a step of the open run, and returns its exit code. Its output goes through the
    /// writer it is given, which is <c>null</c> outside a recorded run.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <param name="command">Runs it.</param>
    /// <param name="ct">A signal.</param>
    public async Task<int> StepAsync(RecordedStep step, Func<TextWriter?, Task<int>> command, CancellationToken ct)
    {
        if (recording is not { } open)
            return await command(null);

        var pathspecs = await TryAsync(() => Task.FromResult(step.Inputs()));
        var compared = step.Compared is { } listed ? await TryAsync(() => Task.FromResult(listed())) : null;
        var before = await FingerprintAsync(ct);
        var uncommitted = await UncommittedAsync(ct);
        var readResults = await TryAsync(() => Task.FromResult(step.Results()));
        var usedBefore = processorTime();
        using var ended = new CancellationTokenSource();
        var samples = TryAsync(() => SampleAsync(open.Machine, ended.Token));
        await using var phases = new PhaseLog(seams.Clock, step.Markers);
        int? exitCode = null;
        try
        {
            return await EndAsync(() => command(new TeeWriter(seams.Output, phases)), code => exitCode = code, ct);
        }
        finally
        {
            var spent = phases.End();
            var used = Math.Round((processorTime() - usedBefore).TotalSeconds, 1);
            await ended.CancelAsync();
            var inputs = before is not null && exitCode is not null && await FingerprintAsync(CancellationToken.None) == before ? before : null;
            var uncommittedAfter = await UncommittedAsync(CancellationToken.None);
            var results = readResults is null ? null : await TryAsync(() => Task.FromResult(readResults()));
            var failure = await TryAsync(() => Task.FromResult(step.InitialRunFailure()!));
            var recorded = new MutationStep(
                step.Project, step.Kind, step.Whole, step.Files, inputs, spent, used, await samples ?? [], results ?? [], exitCode,
                uncommitted is null || uncommittedAfter is null ? null : [.. uncommitted.Union(uncommittedAfter).Order(StringComparer.Ordinal)],
                failure);
            await SaveAsync(open, open.Run with { Steps = [.. open.Run.Steps, recorded] });
        }

        async Task<string?> FingerprintAsync(CancellationToken token)
            => pathspecs is null ? null : await TryAsync(() => git.FingerprintAsync(pathspecs, step.Files, token));

        async Task<IReadOnlyList<string>?> UncommittedAsync(CancellationToken token)
            => compared is null ? null : await TryAsync(() => git.ChangedAsync(open.Run.Commit, compared, token));
    }

    /// <summary>
    /// Runs <paramref name="run"/> and tells <paramref name="ended"/> its exit code, or an error's. A signal's end it
    /// does not tell.
    /// </summary>
    /// <param name="run">The run or step.</param>
    /// <param name="ended">Takes the exit code.</param>
    /// <param name="ct">A signal.</param>
    private static async Task<int> EndAsync(Func<Task<int>> run, Action<int> ended, CancellationToken ct)
    {
        try
        {
            var exitCode = await run();
            ended(exitCode);
            return exitCode;
        }
        catch (Exception error) when (!ct.IsCancellationRequested)
        {
            ended(error is ToolStopException stop ? stop.ExitCode : MutationRun.Failed);
            throw;
        }
    }

    private async Task<Recording> OpenAsync(string? mergeBase, RetestOf? retest, IReadOnlyList<string>? planned, CancellationToken ct)
    {
        var common = await git.CommonDirectoryAsync(ct);
        var machine = new Machine(seams.Runner, HeavyLock.QueueIn(common));
        var run = new MutationRun(
            stack, seams.Clock.GetUtcNow(), await git.BranchAsync(ct), await git.HeadAsync(ct), await machine.PowerAsync(ct), 0, null, [], mergeBase, retest, planned);
        return new Recording(new RunStore(common), machine, seams.Clock.GetTimestamp(), run);
    }

    private Task SaveAsync(Recording open, MutationRun run)
    {
        open.Run = run with { Seconds = Math.Round(seams.Clock.GetElapsedTime(open.Started).TotalSeconds, 1) };
        return TryAsync(() =>
        {
            open.Store.Save(open.Run);
            return Task.FromResult(open.Run);
        });
    }

    private async Task<IReadOnlyList<MachineSample>> SampleAsync(Machine machine, CancellationToken ct)
    {
        var samples = new List<MachineSample>();
        var started = seams.Clock.GetTimestamp();
        try
        {
            while (true)
            {
                await Task.Delay(SampleInterval, seams.Clock, ct);
                samples.Add(await machine.SampleAsync(seams.Clock.GetElapsedTime(started), ct));
            }
        }
        catch (OperationCanceledException)
        {
            return samples;
        }
    }

    private async Task<T?> TryAsync<T>(Func<Task<T>> record)
        where T : class
    {
        try
        {
            return await record();
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            await seams.Say.WriteLineAsync($"not recorded: {error.Message}".AsMemory(), CancellationToken.None);
            return null;
        }
    }

    private sealed class Recording(RunStore store, Machine machine, long started, MutationRun run)
    {
        public RunStore Store => store;

        public Machine Machine => machine;

        public long Started => started;

        public MutationRun Run { get; set; } = run;
    }
}
