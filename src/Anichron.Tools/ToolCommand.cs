using Anichron.Tools.ArchReview;
using Anichron.Tools.Dod;
using Anichron.Tools.HandsOn;
using Anichron.Tools.HeavyTurn;
using Anichron.Tools.Land;
using Anichron.Tools.LightTurn;
using Anichron.Tools.MarkReady;
using Anichron.Tools.Mutation;
using Anichron.Tools.MutationRuns;
using Anichron.Tools.NextWork;
using Anichron.Tools.Processes;
using Anichron.Tools.Releasing;
using Anichron.Tools.Reports;
using Anichron.Tools.Slots;
using Anichron.Tools.Terminal;
using Anichron.Tools.UiMutation;
using Anichron.Tools.Verification;

namespace Anichron.Tools;

/// <summary>What every tool runs against; each builds its own seams from it.</summary>
/// <param name="Runner">Starts every process.</param>
/// <param name="WorkingDirectory">Where the tool was started.</param>
/// <param name="Clock">Every clock read and wait.</param>
/// <param name="Environment">Reads an environment variable.</param>
/// <param name="Output">Its standard output.</param>
/// <param name="Log">Its standard error.</param>
internal sealed record ToolSeams(
    IProcessRunner Runner, string WorkingDirectory, TimeProvider Clock, Func<string, string?> Environment, TextWriter Output, TextWriter Log)
{
    /// <summary><see cref="Log"/> with the tool's name before each line, for what the tool says itself.</summary>
    public TextWriter Say { get; init; } = Log;

    /// <summary>Colours what a person reads; off unless the process has a terminal.</summary>
    public Ink Ink { get; init; } = new(false);

    /// <summary>Whether the process that started this one has gone, at each call.</summary>
    public Func<bool> CallerGone { get; init; } = ParentProcess.WatchGone();
}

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
            ("mutation-runs", MutationRunsTool.RunAsync),
            ("ui-mutation", UiMutationTool.RunAsync),
            ("dod", DodTool.RunAsync),
            ("next-work", NextWorkTool.RunAsync),
            ("hands-on", HandsOnTool.RunAsync),
            ("release-wizard", ReleaseWizardTool.RunAsync),
            ("mark-ready", MarkReadyTool.RunAsync),
            ("arch-review", ArchReviewTool.RunAsync),
            ("verify", VerificationTool.RunAsync),
            ("slots", SlotsTool.RunAsync),
            (HeavyLock.Tool, HeavyTurnTool.RunAsync),
            (LightLock.Tool, LightTurnTool.RunAsync),
        ];

    /// <summary>
    /// Runs the tool <paramref name="arguments"/> names, its <see cref="ToolSeams.Say"/> putting the tool's name before
    /// each line, and returns its exit code. A <see cref="ToolStopException"/> is said there; a run that
    /// <paramref name="ct"/> cancelled ends with the signal's code, unless its stop outlasts the signal.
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

        var say = new PrefixedWriter(seams.Log, $"{arguments[0]}: ");
        try
        {
            return await run([.. arguments.Skip(1)], seams with { Say = say }, ct);
        }
        catch (ToolStopException stop)
        {
            await say.WriteLineAsync(seams.Ink.Error(stop.Message).AsMemory(), CancellationToken.None);
            return ct.IsCancellationRequested && !stop.OutlastsSignal ? signalCode() : stop.ExitCode;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await say.WriteLineAsync("stopped by a signal".AsMemory(), CancellationToken.None);
            return signalCode();
        }
    }
}
