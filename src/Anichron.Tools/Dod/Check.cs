namespace Anichron.Tools.Dod;

/// <summary><c>scripts/dod.sh check</c>: the gated rows, the trigger table and the Rule pointers agree at HEAD.</summary>
/// <param name="git">The repository.</param>
/// <param name="output">Where the violations go.</param>
internal sealed class Check(IDodGit git, TextWriter output)
{
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var head = await git.HeadAsync(ct);
        var rows = Definition.GatedRows(await Definition.RequiredAsync(git, head, Definition.Path, ct));
        var table = TriggerTable.Parse(await Definition.RequiredAsync(git, head, Definition.TriggersPath, ct));
        var sections = new RuleSections(git, head);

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

        foreach (var violation in violations)
            await output.WriteLineAsync(violation.AsMemory(), ct);
        return violations.Count == 0 ? 0 : 1;
    }
}
