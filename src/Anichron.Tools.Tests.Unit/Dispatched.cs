using Anichron.Testing.Time;
using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit;

/// <summary>Runs a tool's own seams through the real dispatcher, which says its stops and ends a signalled run.</summary>
internal static class Dispatched
{
    /// <summary>The signal code a dispatched run ends with when its token is cancelled.</summary>
    public const int SignalCode = 130;

    /// <summary>Runs <paramref name="run"/> as the tool <paramref name="name"/>, and returns the exit code.</summary>
    /// <param name="name">The tool's name, which prefixes what it stops with.</param>
    /// <param name="run">The tool, on its own seams.</param>
    /// <param name="log">Where the dispatcher says a stop.</param>
    /// <param name="ct">The signal.</param>
    public static Task<int> RunAsync(string name, Func<CancellationToken, Task<int>> run, TextWriter log, CancellationToken ct)
        => RunAsync(name, (_, token) => run(token), log, ct);

    /// <summary>Runs <paramref name="run"/> as the tool <paramref name="name"/> on the dispatched seams, and returns the exit code.</summary>
    /// <param name="name">The tool's name, which prefixes what it says and stops with.</param>
    /// <param name="run">The tool, on its own seams built from the dispatched ones.</param>
    /// <param name="log">Where the dispatcher says a stop.</param>
    /// <param name="ct">The signal.</param>
    public static Task<int> RunAsync(string name, Func<ToolSeams, CancellationToken, Task<int>> run, TextWriter log, CancellationToken ct)
        => ToolCommand.RunAsync(
            [(name, (_, seams, token) => run(seams, token))],
            [name],
            new ToolSeams(Substitute.For<IProcessRunner>(), "/", new Timeline().Clock, _ => null, TextWriter.Null, log),
            () => SignalCode,
            ct);
}
