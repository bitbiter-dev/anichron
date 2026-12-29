using Anichron.Testing.Time;
using Anichron.Tools.Processes;
using System.Globalization;
using System.Runtime.InteropServices;

namespace Anichron.Tools.Tests.Unit.Processes;

/// <summary>A command and every process it starts, whether or not their parents still run: one process group of its own.</summary>
/// <param name="file">Where the group's id goes once the command starts.</param>
internal sealed partial class ProcessGroup(string file)
{
    private const int none = 0;
    private const int kill = 9;
    private const int noSuchProcess = 3;
    private const string leadAndRun =
        "setpgrp(0, 0); open(my $id, '>', shift) or die $!; print $id $$; close($id); exec { $ARGV[0] } @ARGV or die \"$ARGV[0]: $!\\n\"";

    private bool empty;

    /// <summary>How long to wait before looking again whether a killed process has exited.</summary>
    public static TimeSpan Poll => TimeSpan.FromMilliseconds(10);

    /// <summary>What starts a command in this group; the command then replaces it, under the same process id.</summary>
    public static string Leader => "perl";

    /// <summary><see cref="Leader"/>'s arguments.</summary>
    /// <param name="fileName">The command.</param>
    /// <param name="arguments">Its arguments.</param>
    public IReadOnlyList<string> Leading(string fileName, IReadOnlyList<string> arguments) => ["-e", leadAndRun, "--", file, fileName, .. arguments];

    /// <summary>Lets go of the id of a group that no process is left in, which the system may give to another.</summary>
    public void ForgetIfEmpty() => empty = !TrySignal(none);

    /// <summary>Kills every process of the group, and returns once they have exited.</summary>
    public async Task StopAsync()
    {
        using var limit = new CancellationTokenSource(Timeline.DefaultSilenceLimit);
        while (!empty && TrySignal(kill) && await RunsAsync(limit.Token))
            await Task.Delay(Poll, limit.Token);
    }

    /// <summary>Kills every process of the group, when its id is written already.</summary>
    public void Kill() => TrySignal(kill);

    /// <summary>Sends <paramref name="signal"/> to the group, and returns whether it still holds a process, one that has exited but was not waited for included.</summary>
    /// <param name="signal">The signal, or <see cref="none"/> to only ask.</param>
    private bool TrySignal(int signal)
        => File.Exists(file)
            && int.TryParse(File.ReadAllText(file), CultureInfo.InvariantCulture, out var id)
            && (Signal(-id, signal) == 0 || Marshal.GetLastPInvokeError() != noSuchProcess);

    private async Task<bool> RunsAsync(CancellationToken ct)
    {
        var id = await File.ReadAllTextAsync(file, ct);
        var listed = await new ProcessRunner().RunAsync("ps", ["-A", "-o", "pgid=,stat="], "/", ct);
        return listed.StandardOutput.Split('\n').Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Any(process => process is [var group, var state] && group == id && !state.StartsWith('Z'));
    }

    [LibraryImport("libc", EntryPoint = "kill", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int Signal(int process, int signal);
}
