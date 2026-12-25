using Anichron.Tools.Processes;
using System.ComponentModel;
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
            Named(ThermalLevels, await AskAsync("notifyutil", ["-g", thermal], ThermalLevel().Match, Match.Empty, ct)),
            await AskAsync("uptime", [], Load().Match, Match.Empty, ct) is { Success: true } load
                ? double.Parse(load.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture)
                : null,
            await OthersAsync(ct));

    public async Task<string?> PowerAsync(CancellationToken ct) => Named(PowerModes, await AskAsync("pmset", ["-g"], PowerMode().Match, Match.Empty, ct));

    private static string? Named(IReadOnlyList<string> names, Match number)
        => number.Success ? names.ElementAtOrDefault(int.Parse(number.Groups[1].Value, CultureInfo.InvariantCulture)) : null;

    /// <summary>How many live processes hold a ticket beside the caller's: a ticket links to <c>&lt;pid&gt;@&lt;start&gt;</c>.</summary>
    /// <param name="ct">A signal.</param>
    private async Task<int?> OthersAsync(CancellationToken ct)
    {
        if (!Directory.Exists(queue))
            return null;
        var holders = new DirectoryInfo(queue).EnumerateFileSystemInfos()
            .Select(ticket => ticket.LinkTarget?.Split('@')[0]).OfType<string>().Order(StringComparer.Ordinal).ToList();
        return holders.Count == 0
            ? 0
            : await AskAsync<int?>(
                "ps", ["-o", "pid=", "-p", string.Join(',', holders)], live => Math.Max(0, live.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length - 1), null, ct);
    }

    /// <summary>What <paramref name="read"/> makes of what <paramref name="command"/> prints.</summary>
    /// <param name="command">The command.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="read">Reads its output.</param>
    /// <param name="missing">The answer where the platform does not have it.</param>
    /// <param name="ct">A signal.</param>
    /// <typeparam name="T">The answer.</typeparam>
    private async Task<T> AskAsync<T>(string command, IReadOnlyList<string> arguments, Func<string, T> read, T missing, CancellationToken ct)
    {
        try
        {
            return read((await runner.RunAsync(command, arguments, anywhere, ct)).StandardOutput);
        }
        catch (Win32Exception)
        {
            return missing;
        }
    }

    [GeneratedRegex(@"thermalpressurelevel (\d)")]
    private static partial Regex ThermalLevel();

    [GeneratedRegex(@"load averages?: (\d+[.,]\d+)")]
    private static partial Regex Load();

    [GeneratedRegex(@"powermode\s+(\d)")]
    private static partial Regex PowerMode();
}
