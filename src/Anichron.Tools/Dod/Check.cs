using System.Text.RegularExpressions;

namespace Anichron.Tools.Dod;

/// <summary><c>scripts/dod.sh check</c>: the gated rows, the trigger table, the Rule pointers and the scripts the gate area calls agree in the working tree.</summary>
/// <param name="git">The repository.</param>
/// <param name="output">Where the violations go.</param>
internal sealed partial class Check(IDodGit git, TextWriter output)
{
    /// <summary>The area whose files, prose aside, it reads for the scripts they call.</summary>
    public const string Gate = "gate";

    public async Task<int> RunAsync(CancellationToken ct)
    {
        var rows = Definition.GatedRows(await Definition.RequiredAsync(git, IDodGit.WorkingTree, Definition.Path, ct));
        var table = TriggerTable.Parse(await Definition.RequiredAsync(git, IDodGit.WorkingTree, Definition.TriggersPath, ct));
        var sections = new RuleSections(git, IDodGit.WorkingTree);

        var violations = new List<string>();
        var ids = rows.Select(row => row.Id).ToHashSet();
        violations.AddRange(ids.Where(id => !table.RowIds.Contains(id)).Select(id => $"{id}: a gated row with no entry in {Definition.TriggersPath}"));
        violations.AddRange(table.RowIds.Where(id => !ids.Contains(id)).Select(id => $"{id}: an entry in {Definition.TriggersPath} with no gated row"));
        if (table.LookRows() is { Count: not 1 } looks)
            violations.Add($"{Definition.TriggersPath} marks {looks.Count} rows look, not one");
        violations.AddRange(table.RowsWithoutArea.Select(id => $"{id}: its area is not in {Definition.TriggersPath}"));
        foreach (var row in rows)
        {
            violations.AddRange((await sections.ResolveAsync(row.Rule, ct))
                .Where(resolved => resolved.Sections is null)
                .Select(resolved => $"{row.Id}: the Rule pointer {resolved.Source.Text} does not resolve"));
        }

        violations.AddRange(await UngatedCallsAsync(table, ct));

        foreach (var violation in violations)
            await output.WriteLineAsync(violation.AsMemory(), ct);
        return violations.Count == 0 ? 0 : 1;
    }

    /// <summary>Each script outside the gate area that a gated file, prose aside, names, with the first such file.</summary>
    /// <param name="table">The trigger table.</param>
    /// <param name="ct">A signal.</param>
    private async Task<List<string>> UngatedCallsAsync(TriggerTable table, CancellationToken ct)
    {
        if (!table.HasArea(Gate))
            return [$"area {Gate}: not in {Definition.TriggersPath}"];

        var files = await git.ListAsync(IDodGit.WorkingTree, ".", ct);
        var ungated = files.Where(path => Script().IsMatch(path) && !table.InArea(Gate, path)).ToList();
        var violations = new List<string>();
        foreach (var caller in files.Where(path => table.InArea(Gate, path) && !table.IgnoresLines(path)))
        {
            var text = await Definition.RequiredAsync(git, IDodGit.WorkingTree, caller, ct);
            foreach (var script in ungated.Where(script => NamesScript(text, script)).ToList())
            {
                violations.Add($"{script}: {caller} calls it, but it is not in area {Gate}");
                ungated.Remove(script);
            }
        }

        return violations;
    }

    private static bool NamesScript(string text, string script)
        => Regex.IsMatch(text, $@"(?<![\w.-]){Regex.Escape(Path.GetFileName(script))}(?![\w-])", RegexOptions.None, TimeSpan.FromSeconds(1));

    [GeneratedRegex("^scripts/[^/]+$")]
    private static partial Regex Script();
}
