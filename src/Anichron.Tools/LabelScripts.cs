using Anichron.Tools.Processes;
using System.Text.Json.Nodes;

namespace Anichron.Tools;

/// <summary>What <c>scripts/issue-readiness.sh</c> reads of an issue.</summary>
/// <param name="Number">Its number.</param>
/// <param name="Url">Its link, which names the repository's owner.</param>
/// <param name="Author">The login of who opened it, an app's as <see cref="GhCli.AppLogin"/> gives it, or <c>null</c> for a deleted account.</param>
/// <param name="Body">Its body.</param>
/// <param name="Labels">Its label names.</param>
/// <param name="OwnerComments">The bodies of the comments the repository owner's account wrote, oldest first.</param>
internal sealed record IssueText(
    int Number, string Url, string? Author, string Body, IReadOnlyList<string> Labels, IReadOnlyList<string> OwnerComments);

/// <summary>The label scripts: <c>scripts/state-labels.sh</c> and <c>scripts/issue-readiness.sh</c>.</summary>
internal interface ILabelScripts
{
    /// <summary>The state labels.</summary>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">The script failed.</exception>
    Task<IReadOnlyList<string>> StateLabelsAsync(CancellationToken ct);

    /// <summary>What <paramref name="issue"/> lacks of a ready issue, one part a line; empty when it carries every part.</summary>
    /// <param name="issue">The issue.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">The script failed.</exception>
    Task<IReadOnlyList<string>> MissingPartsAsync(IssueText issue, CancellationToken ct);
}

/// <summary>Runs the label scripts of the checkout at <paramref name="root"/>.</summary>
/// <param name="runner">Runs them.</param>
/// <param name="root">The checkout's root.</param>
internal sealed class LabelScripts(IProcessRunner runner, string root) : ILabelScripts
{
    /// <summary>The state of an issue an agent may implement.</summary>
    internal const string Ready = "ready-for-agent";

    /// <summary>The state label of an issue only the maintainer can do.</summary>
    internal const string Human = "ready-for-human";

    /// <summary>The state label of an issue without its design note.</summary>
    internal const string Design = "needs-design";

    /// <summary>The state label of an issue that waits for a grilling.</summary>
    internal const string Triage = "needs-triage";

    /// <summary>The state label of an issue that waits for an answer.</summary>
    internal const string Info = "needs-info";

    /// <summary>The label of an issue that goes before every order.</summary>
    internal const string HighPriority = "high-priority";

    public async Task<IReadOnlyList<string>> StateLabelsAsync(CancellationToken ct)
    {
        var script = Path.Combine(root, "scripts", "state-labels.sh");
        var result = await runner.RunAsync(script, [], root, ct);
        return result.ExitCode == 0
            ? Lines(result.StandardOutput)
            : throw new ToolStopException($"{script} failed: {result.StandardError.TrimEnd('\n')}");
    }

    public async Task<IReadOnlyList<string>> MissingPartsAsync(IssueText issue, CancellationToken ct)
    {
        var input = new JsonObject
        {
            ["number"] = issue.Number,
            ["url"] = issue.Url,
            ["author"] = new JsonObject { ["login"] = issue.Author },
            ["body"] = issue.Body,
            ["labels"] = new JsonArray([.. issue.Labels.Select(label => new JsonObject { ["name"] = label })]),
            ["comments"] = new JsonArray([.. issue.OwnerComments.Select(comment => new JsonObject { ["body"] = comment, ["authorAssociation"] = CountedWords.OwnerAssociation })]),
        };
        var script = Path.Combine(root, "scripts", "issue-readiness.sh");
        var result = await runner.RunAsync(script, [], root, input.ToJsonString(), ct);
        return (result.ExitCode, Lines(result.StandardOutput)) switch
        {
            (0, _) => [],
            (1, { Length: > 0 } missing) => missing,
            _ => throw new ToolStopException($"{script} failed: {result.StandardError.TrimEnd('\n')}"),
        };
    }

    private static string[] Lines(string output) => output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
}
