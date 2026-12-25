using System.Globalization;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Stryker;

/// <summary>
/// A report's detected and detectable mutants. Untested mutants are left out, as in Stryker's own arithmetic; a
/// timeout counts as detected; an errored mutant is refused. A detected count of 0 is a valid measurement of a bad suite.
/// </summary>
/// <param name="Detected">Killed or timed out.</param>
/// <param name="Total">Detected, survived or not covered.</param>
internal sealed record Tally(int Detected, int Total)
{
    /// <summary>The score in percent, to two decimals: the one place a tally becomes a percentage.</summary>
    public double Score => Math.Round(Detected * 10000.0 / Total, MidpointRounding.AwayFromZero) / 100;

    /// <summary><see cref="Score"/> as the reports print it.</summary>
    public string ScoreText => Score.ToString(CultureInfo.InvariantCulture);

    /// <summary>Whether <paramref name="status"/> is a detected mutant's.</summary>
    /// <param name="status">A mutant's status.</param>
    public static bool IsDetected(string status) => status is "Killed" or "Timeout";

    /// <summary>Whether <paramref name="status"/> counts: detected, survived or not covered.</summary>
    /// <param name="status">A mutant's status.</param>
    public static bool IsValid(string status) => IsDetected(status) || status is "Survived" or "NoCoverage";

    /// <summary>Whether <paramref name="status"/> is a mutant the run had not finished with.</summary>
    /// <param name="status">A mutant's status.</param>
    public static bool IsPending(string status) => status == "Pending";

    /// <summary>Whether <paramref name="status"/> is an errored mutant's: its run ended in an error, not a test result.</summary>
    /// <param name="status">A mutant's status.</param>
    public static bool IsErrored(string status) => status == "RuntimeError";

    /// <summary>Whether <paramref name="status"/> is a mutant no test ran against: ignored, or failing to compile.</summary>
    /// <param name="status">A mutant's status.</param>
    public static bool IsUntested(string status) => status is "Ignored" or "CompileError";

    /// <summary>
    /// The tally of <paramref name="report"/>, which every command goes through. It refuses a pending mutant (the run
    /// did not finish), an errored one, named (no test is known to detect it), and a report with no detectable mutant
    /// (it measured nothing).
    /// </summary>
    /// <param name="report">The report.</param>
    /// <exception cref="ToolStopException">It refuses.</exception>
    public static Tally Of(StrykerReport report)
    {
        var statuses = report.Statuses.Values.ToList();
        var pending = statuses.Count(IsPending);
        if (pending > 0)
        {
            throw new ToolStopException(
                $"{report.Path} has {pending} pending mutant(s) — the run did not finish, so any score would read better than reality");
        }

        var errored = report.Files
            .SelectMany(file => StrykerReport.Mutants(file.Value)
                .Where(mutant => IsErrored(StrykerReport.Status(mutant)))
                .Select(mutant => $"  {Named(file.Key, mutant)}"))
            .ToList();
        if (errored.Count > 0)
        {
            throw new ToolStopException(
                $"{report.Path} has {errored.Count} errored mutant(s) — each ended in an error, not a test result, so no test is known to detect it:\n{string.Join('\n', errored)}");
        }

        var total = statuses.Count(IsValid);
        return total > 0
            ? new Tally(statuses.Count(IsDetected), total)
            : throw new ToolStopException($"no detectable mutants in {report.Path} — refusing to report a number");
    }

    /// <summary><paramref name="mutant"/> as a refusal names it: file, line, mutator and the reason's first line.</summary>
    /// <param name="file">Its file.</param>
    /// <param name="mutant">Its object.</param>
    public static string Named(string file, JsonNode mutant)
        => $"{file}:{mutant["location"]!["start"]!["line"]} {mutant["mutatorName"]}: {Reason(mutant) ?? "no reason given"}";

    /// <summary>The first line of the reason for <paramref name="mutant"/>'s status, if it gives one.</summary>
    /// <param name="mutant">A mutant's object.</param>
    public static string? Reason(JsonNode mutant) => mutant["statusReason"]?.GetValue<string>().Split('\n')[0];

    /// <summary>The tally as one JSON object: <c>{"detected", "total", "score"}</c>.</summary>
    public string Json() => new JsonObject { ["detected"] = Detected, ["total"] = Total, ["score"] = Score }.ToJsonString();
}
