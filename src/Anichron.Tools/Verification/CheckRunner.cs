using Anichron.Tools.Processes;
using System.ComponentModel;
using System.Globalization;

namespace Anichron.Tools.Verification;

/// <summary>Runs checks one at a time, each in its slot, and records them as one run. A failed record is said and changes nothing.</summary>
/// <param name="git">The checkout.</param>
/// <param name="seams">What the tool runs against, in the checkout.</param>
internal sealed class CheckRunner(GitCli git, ToolSeams seams)
{
    /// <summary>What a shell exits with when it cannot find a command.</summary>
    private const int notStarted = 127;

    private readonly List<CheckRun> checks = [];
    private readonly Func<bool> callerGone = ParentProcess.WatchGone();

    /// <summary>The checks the run left out.</summary>
    public List<string> Skipped { get; } = [];

    /// <summary>The changed files the run found no area for.</summary>
    public List<string> Unknown { get; } = [];

    /// <summary>Runs <paramref name="run"/>, whose checks go through <see cref="CheckAsync"/>, records them, and returns its exit code.</summary>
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

    /// <summary>Runs a check once it has its slot.</summary>
    /// <param name="name">What the record calls it.</param>
    /// <param name="call">The check.</param>
    /// <param name="output">Where its output goes, or <c>null</c> for this process's own.</param>
    /// <param name="ct">A signal.</param>
    public async Task<CheckRun> CheckAsync(string name, CheckCall call, TextWriter? output, CancellationToken ct)
    {
        var asked = seams.Clock.GetTimestamp();
        long? started = null;
        int? exitCode = null;
        CheckRun ended;
        try
        {
            exitCode = call.Stack
                ? await InTurnAsync(await LockQueue.OpenInCheckoutAsync(name, seams, callerGone, ct), _ => InSlotAsync())
                : await InSlotAsync();
        }
        finally
        {
            var now = seams.Clock.GetTimestamp();
            ended = new CheckRun(name, call.Slot, Seconds(asked, started ?? now), Seconds(started ?? now, now), exitCode);
            checks.Add(ended);
        }

        return ended;

        async Task<int> InSlotAsync() => call.Slot switch
        {
            Slot.Light => await InTurnAsync(await LockQueue.OpenAsync(await LightLock.LockAsync(git, ct), seams, callerGone, ct), StartAsync),
            Slot.Heavy => await InTurnAsync(await LockQueue.OpenAsync(await HeavyLock.LockAsync(git, ct), seams, callerGone, ct), StartAsync),
            _ => await StartAsync(ct),
        };

        Task<int> InTurnAsync(LockQueue queue, Func<CancellationToken, Task<int>> work) => queue.RunAsync(TurnKind.Short, $"verify {name}", work, ct);

        Task<int> StartAsync(CancellationToken token)
        {
            started = seams.Clock.GetTimestamp();
            return call.Stack ? new E2EStack(seams).RunAsync(RunAsync, token) : RunAsync(new Dictionary<string, string>(), token);
        }

        async Task<int> RunAsync(IReadOnlyDictionary<string, string> environment, CancellationToken token)
        {
            string[] arguments = [.. call.Command.Skip(1)];
            return await StartingAsync(call.Command[0], output ?? seams.Say, () => (output, call.Slot) switch
            {
                (not null, _) => seams.Runner.StreamAsync(call.Command[0], arguments, call.Directory, environment, output, token),
                (_, Slot.Own) => seams.Runner.RunUntilItStopsAsync(call.Command[0], arguments, call.Directory, environment, null, token),
                _ => seams.Runner.RunAttachedAsync(call.Command[0], arguments, call.Directory, environment, token),
            });
        }
    }

    /// <summary>Runs a program, or says that it cannot be started.</summary>
    /// <param name="program">Its name.</param>
    /// <param name="output">Where that is said.</param>
    /// <param name="run">Runs it.</param>
    /// <returns>Its exit code, or a shell's for a command it cannot find.</returns>
    internal static async Task<int> StartingAsync(string program, TextWriter output, Func<Task<int>> run)
    {
        try
        {
            return await run();
        }
        catch (Win32Exception error)
        {
            await output.WriteLineAsync($"cannot start {program}: {error.Message}".AsMemory(), CancellationToken.None);
            return notStarted;
        }
    }

    private double Seconds(long from, long to) => Math.Round(seams.Clock.GetElapsedTime(from, to).TotalSeconds, 1);
}
