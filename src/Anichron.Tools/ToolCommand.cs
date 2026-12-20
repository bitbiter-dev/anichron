using Anichron.Tools.Dod;
using Anichron.Tools.HandsOn;
using Anichron.Tools.Land;
using Anichron.Tools.Mutation;
using Anichron.Tools.NextWork;
using Anichron.Tools.Processes;
using Anichron.Tools.Reports;
using Anichron.Tools.UiMutation;

namespace Anichron.Tools;

/// <summary>What every tool runs against; each builds its own seams from it.</summary>
/// <param name="Runner">Starts every process.</param>
/// <param name="WorkingDirectory">Where the tool was started.</param>
/// <param name="Clock">Every clock read and wait.</param>
/// <param name="Environment">Reads an environment variable.</param>
/// <param name="Output">Its standard output.</param>
/// <param name="Log">Its standard error.</param>
internal sealed record ToolSeams(
    IProcessRunner Runner, string WorkingDirectory, TimeProvider Clock, Func<string, string?> Environment, TextWriter Output, TextWriter Log);

/// <summary>A tool's entry point: runs it on its arguments, and returns its exit code.</summary>
/// <param name="arguments">The arguments after the tool's name.</param>
/// <param name="seams">What it runs against.</param>
/// <param name="ct">A signal.</param>
internal delegate Task<int> Tool(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct);

internal static class ToolCommand
{
    /// <summary>Each tool by its name, the first argument.</summary>
    internal static IReadOnlyList<(string Name, Tool Run)> Tools
        => [
            ("land", LandTool.RunAsync),
            ("mutation-changed", MutationChangedTool.RunAsync),
            ("mutation-report", MutationReportTool.RunAsync),
            ("ui-mutation", UiMutationTool.RunAsync),
            ("dod", DodTool.RunAsync),
            ("next-work", NextWorkTool.RunAsync),
            ("hands-on", HandsOnTool.RunAsync),
        ];

    /// <summary>
    /// Runs the tool <paramref name="arguments"/> names, and returns its exit code. A <see cref="ToolStopException"/>
    /// is said with the tool's name before each line; a run that <paramref name="ct"/> cancelled ends with the signal's code,
    /// unless its stop outlasts the signal.
    /// </summary>
    /// <param name="arguments">The tool's name, then its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="signalCode">The exit code of the signal that cancelled <paramref name="ct"/>.</param>
    /// <param name="ct">A signal.</param>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, Func<int> signalCode, CancellationToken ct)
        => RunAsync(Tools, arguments, seams, signalCode, ct);

    /// <summary>Runs one of <paramref name="tools"/> as the other overload does.</summary>
    /// <param name="tools">The tools by name.</param>
    /// <param name="arguments">The tool's name, then its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="signalCode">The exit code of the signal that cancelled <paramref name="ct"/>.</param>
    /// <param name="ct">A signal.</param>
    internal static async Task<int> RunAsync(
        IReadOnlyList<(string Name, Tool Run)> tools, IReadOnlyList<string> arguments, ToolSeams seams, Func<int> signalCode, CancellationToken ct)
    {
        if (arguments.Count == 0 || tools.FirstOrDefault(tool => tool.Name == arguments[0]).Run is not { } run)
        {
            await seams.Log.WriteLineAsync(
                $"usage: Anichron.Tools {string.Join(" | ", tools.Select(tool => tool.Name))} [<argument>...]".AsMemory(), CancellationToken.None);
            return 2;
        }

        try
        {
            return await run([.. arguments.Skip(1)], seams, ct);
        }
        catch (ToolStopException stop)
        {
            await SayAsync(seams.Log, arguments[0], stop.Message);
            return ct.IsCancellationRequested && !stop.OutlastsSignal ? signalCode() : stop.ExitCode;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await SayAsync(seams.Log, arguments[0], "stopped by a signal");
            return signalCode();
        }
    }

    private static async Task SayAsync(TextWriter log, string tool, string message)
    {
        foreach (var line in message.Split('\n'))
            await log.WriteLineAsync($"{tool}: {line}".AsMemory(), CancellationToken.None);
    }
}
