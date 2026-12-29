using Anichron.Tools.Processes;
using System.Globalization;

namespace Anichron.Tools.Verification;

/// <summary>Runs checks, each in its slot, and records them as one run. A failed record is said and changes nothing.</summary>
/// <param name="git">The checkout.</param>
/// <param name="seams">What the tool runs against, in the checkout.</param>
internal sealed class CheckRunner(GitCli git, ToolSeams seams)
{
    private readonly List<CheckRun> checks = [];
    private readonly TextWriter turnsSay = TextWriter.Synchronized(seams.Say);

    /// <summary>The checks the run left out.</summary>
    public List<string> Skipped { get; } = [];

    /// <summary>The changed files the run found no area for.</summary>
    public List<string> Unknown { get; } = [];

    /// <summary>Runs <paramref name="run"/>, whose checks go through <see cref="Start"/> and <see cref="EndAsync"/>, records them, and returns its exit code.</summary>
    /// <param name="whole">Whether it is the whole run.</param>
    /// <param name="run">The run.</param>
    /// <param name="ct">A signal; the run is recorded as far as it came.</param>
    public async Task<int> RecordAsync(bool whole, Func<Task<int>> run, CancellationToken ct)
    {
        var opened = new VerificationRun(
            seams.Clock.GetUtcNow(), await git.BranchAsync(ct), await git.HeadAsync(ct), await git.IsDirtyAsync(["."], ct), whole, checks, Skipped, Unknown, null);
        var folder = new RecordFolder<VerificationRun>(Path.Combine(await git.CommonDirectoryAsync(ct), "anichron-verification-runs"));
        int? exitCode = null;
        try
        {
            var ended = await run();
            exitCode = ended;
            return ended;
        }
        finally
        {
            try
            {
                folder.Save(string.Create(CultureInfo.InvariantCulture, $"{opened.Started:yyyyMMdd'T'HHmmss}-{Environment.ProcessId}"), opened with { ExitCode = exitCode });
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                await seams.Say.WriteLineAsync($"not recorded: {error.Message}".AsMemory(), CancellationToken.None);
            }
        }
    }

    /// <summary>
    /// Keeps the time the branch's work began, which every light check then only reads: several that write it at once
    /// would shut each other out of the git config.
    /// </summary>
    /// <param name="ct">A signal.</param>
    public Task KeepWorkPlaceAsync(CancellationToken ct) => new WorkPlace(git, seams.Clock, seams.Say).SinceAsync(ct);

    /// <summary>
    /// Starts a check, which runs once it has its slot. One with an <paramref name="output"/> waits for a light slot in
    /// the <c>light-turn</c> tool.
    /// </summary>
    /// <param name="name">What the record calls it.</param>
    /// <param name="call">The check.</param>
    /// <param name="output">Where its output goes, or <c>null</c> for this process's own.</param>
    /// <param name="ct">A signal.</param>
    /// <returns>The check, for <see cref="EndAsync"/>.</returns>
    public RunningCheck Start(string name, CheckCall call, TextWriter? output, CancellationToken ct)
    {
        return new RunningCheck(name, call.Slot, seams.Clock, check => (output, call.Slot) switch
        {
            (not null, Slot.Light) => InTurnProcessAsync(check, output),
            _ when call.Stack => InStackAsync(check),
            _ => InSlotAsync(check),
        });

        async Task<int> InTurnProcessAsync(RunningCheck check, TextWriter rest)
        {
            await using var turn = new TurnOutput(name, check, turnsSay, rest);
            check.MarkStarted();
            var exitCode = await LightLock.RunAsync(seams.Runner, TextOf(name), call.Command, call.Directory, turn, ct);
            turn.End();
            return exitCode;
        }

        async Task<int> InStackAsync(RunningCheck check)
            => await InTurnAsync(await LockQueue.OpenInCheckoutAsync(name, seams, seams.CallerGone, ct), _ => InSlotAsync(check));

        async Task<int> InSlotAsync(RunningCheck check) => call.Slot switch
        {
            Slot.Light => await InTurnAsync(await LockQueue.OpenAsync(await LightLock.LockAsync(git, ct), seams, seams.CallerGone, ct), token => StartAsync(check, token)),
            Slot.Heavy => await InTurnAsync(await LockQueue.OpenAsync(await HeavyLock.LockAsync(git, ct), seams, seams.CallerGone, ct), token => StartAsync(check, token)),
            _ => await StartAsync(check, ct),
        };

        Task<int> InTurnAsync(LockQueue queue, Func<CancellationToken, Task<int>> work) => queue.RunAsync(TurnKind.Short, TextOf(name), work, ct);

        Task<int> StartAsync(RunningCheck check, CancellationToken token)
        {
            check.MarkStarted();
            return call.Stack ? new E2EStack(seams).RunAsync(RunAsync, token) : RunAsync(new Dictionary<string, string>(), token);
        }

        Task<int> RunAsync(IReadOnlyDictionary<string, string> environment, CancellationToken token)
        {
            string[] arguments = [.. call.Command.Skip(1)];
            return CommandStart.RunAsync(call.Command[0], output ?? seams.Say, () => (output, call.Slot) switch
            {
                (not null, _) => seams.Runner.StreamAsync(call.Command[0], arguments, call.Directory, environment, output, token),
                (_, Slot.Own) => seams.Runner.RunUntilItStopsAsync(call.Command[0], arguments, call.Directory, environment, null, token),
                _ => seams.Runner.RunAttachedAsync(call.Command[0], arguments, call.Directory, environment, token),
            });
        }
    }

    /// <summary>Waits until a check has ended, records it, and returns the record.</summary>
    /// <param name="check">The check.</param>
    public async Task<CheckRun> EndAsync(RunningCheck check)
    {
        try
        {
            await check.UntilEndedAsync();
        }
        finally
        {
            checks.Add(check.Record());
        }

        return checks[^1];
    }

    /// <summary>What others waiting for its slot read a check as.</summary>
    /// <param name="name">The check.</param>
    private static string TextOf(string name) => $"verify {name}";
}
