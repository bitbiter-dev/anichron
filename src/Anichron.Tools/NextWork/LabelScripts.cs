using Anichron.Tools.Processes;
using System.Text.Json.Nodes;

namespace Anichron.Tools.NextWork;

/// <summary>The label scripts the report asks: <c>scripts/state-labels.sh</c> and <c>scripts/issue-readiness.sh</c>.</summary>
internal interface ILabelScripts
{
    /// <summary>The state labels.</summary>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">The script failed.</exception>
    Task<IReadOnlyList<string>> StateLabelsAsync(CancellationToken ct);

    /// <summary>Whether <paramref name="issue"/> carries what a ready issue does.</summary>
    /// <param name="issue">The issue.</param>
    /// <param name="ct">A signal.</param>
    Task<bool> PassesReadinessAsync(OpenIssue issue, CancellationToken ct);
}

/// <summary>Runs the label scripts of the checkout at <paramref name="root"/>.</summary>
/// <param name="runner">Runs them.</param>
/// <param name="root">The checkout's root.</param>
internal sealed class LabelScripts(IProcessRunner runner, string root) : ILabelScripts
{
    public async Task<IReadOnlyList<string>> StateLabelsAsync(CancellationToken ct)
    {
        var script = Path.Combine(root, "scripts", "state-labels.sh");
        var result = await runner.RunAsync(script, [], root, ct);
        return result.ExitCode == 0
            ? result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            : throw new ToolStopException($"{script} failed: {result.StandardError.TrimEnd('\n')}");
    }

    public async Task<bool> PassesReadinessAsync(OpenIssue issue, CancellationToken ct)
    {
        var input = new JsonObject
        {
            ["number"] = issue.Number,
            ["body"] = issue.Body,
            ["labels"] = new JsonArray([.. issue.Labels.Select(label => new JsonObject { ["name"] = label })]),
            ["comments"] = new JsonArray([.. issue.Comments.Select(comment => new JsonObject { ["body"] = comment.Body })]),
        };
        var result = await runner.RunAsync(Path.Combine(root, "scripts", "issue-readiness.sh"), [], root, input.ToJsonString(), ct);
        return result.ExitCode == 0;
    }
}
