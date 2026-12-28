using System.ComponentModel;
using System.Globalization;
using Anichron.Tools.Processes;

namespace Anichron.Tools.Verification;

/// <summary>Runs checks one at a time, each in its slot, and records them as one run. A failed record is said and changes nothing.</summary>
/// <param name="git">The checkout.</param>
/// <param name="seams">What the tool runs against, in the checkout.</param>
internal sealed class CheckRunner(GitCli git, ToolSeams seams)
{
    /// <summary>What a shell exits with when it cannot find a command.</summary>
    private const int notStarted = 127;

    private readonly List<CheckRun> checks = [];

    /// <summary>Runs <paramref name="run"/>, whose checks go through <see cref="CheckAsync"/>, records them, and returns its exit code.</summary>
    /// <param name="whole">Whether it is the whole run.</param>
    /// <param name="run">The run.</param>
    /// <param name="ct">A signal; the checks that ended before it are recorded.</param>
    public async Task<int> RecordAsync(bool whole, Func<Task<int>> run, CancellationToken ct)
    {
        var opened = new VerificationRun(
            seams.Clock.GetUtcNow(), await git.BranchAsync(ct), await git.HeadAsync(ct), await git.IsDirtyAsync(["."], ct), whole, checks);
        var folder = new RecordFolder<VerificationRun>(Path.Combine(await git.CommonDirectoryAsync(ct), "anichron-verification-runs"));
        try
        {
            return await run();
        }
        finally
        {
            try
            {
                folder.Save(string.Create(CultureInfo.InvariantCulture, $"{opened.Started:yyyyMMdd'T'HHmmss}-{Environment.ProcessId}"), opened);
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
        var started = asked;
        var exitCode = call.Slot switch
        {
            Slot.Light => await InTurnAsync(await LightLock.LockAsync(git, ct)),
            Slot.Heavy => await InTurnAsync(await HeavyLock.LockAsync(git, ct)),
            _ => await StartAsync(ct),
        };
        var ended = new CheckRun(
            name, call.Slot, Seconds(seams.Clock.GetElapsedTime(asked, started)), Seconds(seams.Clock.GetElapsedTime(started)), exitCode);
        checks.Add(ended);
        return ended;

        async Task<int> InTurnAsync(MachineLock machineLock)
            => await (await LockQueue.OpenAsync(machineLock, seams, ct)).RunAsync(TurnKind.Short, $"verify {name}", StartAsync, ct);

        async Task<int> StartAsync(CancellationToken token)
        {
            started = seams.Clock.GetTimestamp();
            string[] arguments = [.. call.Command.Skip(1)];
            try
            {
                return output is null
                    ? await seams.Runner.RunAttachedAsync(call.Command[0], arguments, call.Directory, new Dictionary<string, string>(), token)
                    : await seams.Runner.StreamAsync(call.Command[0], arguments, call.Directory, output, token);
            }
            catch (Win32Exception error)
            {
                await (output ?? seams.Say).WriteLineAsync($"cannot start {call.Command[0]}: {error.Message}".AsMemory(), CancellationToken.None);
                return notStarted;
            }
        }
    }

    private static double Seconds(TimeSpan time) => Math.Round(time.TotalSeconds, 1);
}
