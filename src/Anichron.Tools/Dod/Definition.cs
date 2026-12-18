using System.Text.RegularExpressions;

namespace Anichron.Tools.Dod;

/// <summary>A row of the Definition of Done.</summary>
/// <param name="Id">Its id.</param>
/// <param name="Trigger">When it applies.</param>
/// <param name="Obligation">What it obliges the PR to check.</param>
/// <param name="Rule">Where the rule that decides it is.</param>
/// <param name="Kind"><c>diff</c> or <c>judgement</c>.</param>
internal sealed record DodRow(string Id, string Trigger, string Obligation, string Rule, string Kind);

/// <summary>The gated rows of <c>.claude/docs/definition-of-done.md</c>, under its <c>## Rows</c>.</summary>
internal static partial class Definition
{
    public const string Path = ".claude/docs/definition-of-done.md";

    public const string TriggersPath = ".claude/docs/dod-triggers.json";

    /// <summary>The file <paramref name="path"/> at <paramref name="revision"/>.</summary>
    /// <param name="git">The repository.</param>
    /// <param name="revision">The commit.</param>
    /// <param name="path">The file.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="DodStopException">The commit has no such file.</exception>
    public static async Task<string> RequiredAsync(IDodGit git, string revision, string path, CancellationToken ct)
        => await git.ShowAsync(revision, path, ct) ?? throw new DodStopException($"{revision} has no {path}");

    public static IReadOnlyList<DodRow> GatedRows(string text)
    {
        var rows = new List<DodRow>();
        var inRows = false;
        foreach (var line in text.Replace("\r", "", StringComparison.Ordinal).Split('\n'))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
                inRows = line.TrimEnd() == "## Rows";
            else if (inRows && Cells.Split(line) is [_, var id, var trigger, var obligation, var rule, var kind, _] && RowId().IsMatch(id))
                rows.Add(new DodRow(id, trigger, obligation, rule, kind));
        }

        return rows;
    }

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex RowId();
}

internal static partial class Cells
{
    /// <summary>A table line's cells, split on every <c>|</c> not written <c>\|</c>, each trimmed.</summary>
    /// <param name="line">The line.</param>
    public static string[] Split(string line) => [.. Pipe().Split(line).Select(cell => cell.Trim())];

    [GeneratedRegex(@"(?<!\\)\|")]
    private static partial Regex Pipe();
}
