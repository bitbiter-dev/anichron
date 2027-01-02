using System.Globalization;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Processes;

/// <summary>The machine's processes, each named <c>&lt;pid&gt;@&lt;start time&gt;</c> as <c>scripts/with-lock.sh</c> names them.</summary>
internal interface IProcessTable
{
    /// <summary>This process's id.</summary>
    int Own { get; }

    /// <summary>The names of those of <paramref name="processIds"/> that run, and always this process's, by id.</summary>
    /// <param name="processIds">The ids.</param>
    /// <param name="ct">A signal.</param>
    Task<IReadOnlyDictionary<int, string>> RunningAsync(IEnumerable<int> processIds, CancellationToken ct);
}

/// <summary><see cref="IProcessTable"/> on <c>ps</c>, in the C locale and UTC so that every caller reads one start time alike.</summary>
/// <param name="runner">Starts it.</param>
internal sealed partial class ProcessTable(IProcessRunner runner) : IProcessTable
{
    private const string anywhere = "/";

    public int Own => Environment.ProcessId;

    /// <inheritdoc/>
    /// <exception cref="ToolStopException"><c>ps</c> does not list this process, so it says nothing about the others.</exception>
    public async Task<IReadOnlyDictionary<int, string>> RunningAsync(IEnumerable<int> processIds, CancellationToken ct)
    {
        var asked = string.Join(',', processIds.Append(Own).Distinct().Select(id => id.ToString(CultureInfo.InvariantCulture)));
        var result = await runner.RunAsync("env", ["LC_ALL=C", "TZ=UTC", "ps", "-o", "pid=,lstart=", "-p", asked], anywhere, ct);
        var running = Listed().Matches(result.StandardOutput).ToDictionary(
            line => int.Parse(line.Groups[1].Value, CultureInfo.InvariantCulture),
            line => $"{line.Groups[1].Value}@{Spaces().Replace(line.Groups[2].Value, "_")}");
        return running.ContainsKey(Own)
            ? running
            : throw new ToolStopException($"ps does not list this process: {result.StandardError.TrimEnd()}");
    }

    [GeneratedRegex(@"^ *(\d+) +(.+)$", RegexOptions.Multiline)]
    private static partial Regex Listed();

    [GeneratedRegex(" +")]
    private static partial Regex Spaces();
}
