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
    public async Task<int> RunAsync(Func<Task<int>> run, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(seams.Environment("CI")) || await TryAsync(() => OpenAsync(ct)) is not { } opened)
            return await run();

        recording = opened;
        int? exitCode = null;
        try
        {
            exitCode = await run();
            return exitCode.Value;
        }
        catch (ToolStopException stop) when (!ct.IsCancellationRequested)
        {
            exitCode = stop.ExitCode;
            throw;
        }
        finally
        {
            await SaveAsync(opened, opened.Run with { ExitCode = exitCode });
            await Lines.WriteAsync(seams.Output, Breakdown.Of(opened.Run));
        }
    }

    /// <summary>
    /// Runs <paramref name="command"/> as a step of the open run, and returns its exit code. Its output goes through the
    /// writer it is given, or outside a recorded run to the step's <see cref="RecordedStep.Unrecorded"/>.
    /// </summary>
    /// <param name="step">The step.</param>
    /// <param name="command">Runs it.</param>
    /// <param name="ct">A signal.</param>
    public async Task<int> StepAsync(RecordedStep step, Func<TextWriter?, Task<int>> command, CancellationToken ct)
    {
        if (recording is not { } open)
            return await command(step.Unrecorded);

        var before = await TryAsync(() => git.FingerprintAsync(step.Inputs, step.Files, ct));
        var usedBefore = processorTime();
        using var ended = new CancellationTokenSource();
        var samples = TryAsync(() => SampleAsync(open.Machine, ended.Token));
        await using var phases = new PhaseLog(seams.Clock, step.Markers);
        int? exitCode = null;
        try
        {
            exitCode = await command(new TeeWriter(seams.Output, phases));
            return exitCode.Value;
        }
        finally
        {
            var spent = phases.End();
            var used = Math.Round((processorTime() - usedBefore).TotalSeconds, 1);
            await ended.CancelAsync();
            var inputs = before is not null && exitCode is not null
                && await TryAsync(() => git.FingerprintAsync(step.Inputs, step.Files, CancellationToken.None)) == before ? before : null;
            var results = await TryAsync(() => Task.FromResult(step.Results()));
            var recorded = new MutationStep(
                step.Project, step.Kind, step.Whole, step.Files, inputs, spent, used, await samples ?? [], results ?? [], exitCode);
            await SaveAsync(open, open.Run with { Steps = [.. open.Run.Steps, recorded] });
        }
    }

    private async Task<Recording> OpenAsync(CancellationToken ct)
    {
        var common = await git.CommonDirectoryAsync(ct);
        var machine = new Machine(seams.Runner, HeavyLock.QueueIn(common));
        var run = new MutationRun(
            stack, seams.Clock.GetUtcNow(), await git.BranchAsync(ct), await git.HeadAsync(ct), await machine.PowerAsync(ct), 0, null, []);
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
