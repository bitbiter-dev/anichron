using Anichron.Tools.Processes;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Stryker.Runs;

/// <summary>Reads the state of the machine a run is on, without root; <c>null</c> for what the platform does not offer.</summary>
/// <param name="runner">Starts the system's own commands.</param>
/// <param name="queue">The heavy lock's queue (<see cref="HeavyLock.QueueIn"/>).</param>
internal sealed partial class Machine(IProcessRunner runner, string queue)
{
    private const string anywhere = "/";
    private const string thermal = "com.apple.system.thermalpressurelevel";

    /// <summary>macOS's thermal pressure levels by number, coolest first (<c>OSThermalNotification.h</c>).</summary>
    public static List<string> ThermalLevels => ["nominal", "moderate", "heavy", "trapping", "sleeping"];

    private static IReadOnlyList<string> PowerModes => ["automatic", "low", "high"];

    /// <summary>Its state now, taken while the caller's command holds or awaits the heavy lock.</summary>
    /// <param name="at">The time since the command started.</param>
    /// <param name="ct">A signal.</param>
    public async Task<MachineSample> SampleAsync(TimeSpan at, CancellationToken ct)
        => new(
            Math.Round(at.TotalSeconds),
            Named(ThermalLevels, ThermalLevel().Match(await AskAsync("notifyutil", ["-g", thermal], ct))),
            Load().Match(await AskAsync("uptime", [], ct)) is { Success: true } load
                ? double.Parse(load.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture)
                : null,
            Others());

    public async Task<string?> PowerAsync(CancellationToken ct) => Named(PowerModes, PowerMode().Match(await AskAsync("pmset", ["-g"], ct)));

    private static string? Named(IReadOnlyList<string> names, Match number)
        => number.Success ? names.ElementAtOrDefault(int.Parse(number.Groups[1].Value, CultureInfo.InvariantCulture)) : null;

    private int? Others()
        => Directory.Exists(queue)
            ? Math.Max(0, new DirectoryInfo(queue).EnumerateFileSystemInfos().Count(entry => entry.Name.All(char.IsAsciiDigit) && IsHeld(entry)) - 1)
            : null;

    /// <summary>Whether the process a ticket names, <c>&lt;pid&gt;@&lt;start&gt;</c>, still runs.</summary>
    /// <param name="ticket">The ticket.</param>
    private static bool IsHeld(FileSystemInfo ticket)
    {
        if (!int.TryParse(ticket.LinkTarget?.Split('@')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var id))
            return false;
        try
        {
            using var holder = Process.GetProcessById(id);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private async Task<string> AskAsync(string command, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        try
        {
            return (await runner.RunAsync(command, arguments, anywhere, ct)).StandardOutput;
        }
        catch (Win32Exception)
        {
            return "";
        }
    }

    [GeneratedRegex(@"thermalpressurelevel (\d)")]
    private static partial Regex ThermalLevel();

    [GeneratedRegex(@"load averages?: (\d+[.,]\d+)")]
    private static partial Regex Load();

    [GeneratedRegex(@"powermode\s+(\d)")]
    private static partial Regex PowerMode();
}
