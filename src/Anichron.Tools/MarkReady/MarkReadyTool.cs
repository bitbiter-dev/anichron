using System.Globalization;

namespace Anichron.Tools.MarkReady;

/// <summary>The waits of <see cref="ReadyMarker"/>.</summary>
/// <param name="Poll">Between looks.</param>
/// <param name="Timeout">How long both waits may take together.</param>
internal sealed record MarkReadySettings(TimeSpan Poll, TimeSpan Timeout)
{
    public static MarkReadySettings Default => new(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(10));
}

/// <summary>The <c>mark-ready</c> tool (<c>scripts/mark-ready.sh</c>), <see cref="ReadyMarker"/>.</summary>
internal static class MarkReadyTool
{
    private const string usage = "usage: scripts/mark-ready.sh <issue> [--release <label>]";

    /// <summary>Runs the tool against the checkout it was started in and its GitHub repository.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="seams">What it runs against.</param>
    /// <param name="ct">A signal.</param>
    public static Task<int> RunAsync(IReadOnlyList<string> arguments, ToolSeams seams, CancellationToken ct)
        => RunAsync(
            arguments,
            new ReadyMarker(
                new IssuesPort(new GhCli(seams.Runner, seams.WorkingDirectory)),
                new LabelScripts(seams.Runner, seams.WorkingDirectory),
                seams.Clock,
                MarkReadySettings.Default,
                seams.Output,
                seams.Say),
            ct);

    /// <summary>Runs <paramref name="marker"/> on <paramref name="arguments"/>.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="marker">What marks the issue.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">A usage error, or the issue was not marked ready.</exception>
    internal static Task<int> RunAsync(IReadOnlyList<string> arguments, ReadyMarker marker, CancellationToken ct)
        => arguments switch
        {
            [var issue] when Number(issue) is { } number => marker.MarkAsync(number, null, ct),
            [var issue, "--release", var release] when Number(issue) is { } number => marker.MarkAsync(number, release, ct),
            _ => throw new ToolStopException(usage, 2),
        };

    private static int? Number(string argument)
        => int.TryParse(argument, NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0 ? number : null;
}
