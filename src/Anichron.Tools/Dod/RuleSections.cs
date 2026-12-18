namespace Anichron.Tools.Dod;

/// <summary>A Rule source and the sections it resolved to at a revision.</summary>
/// <param name="Source">The source.</param>
/// <param name="Sections">Its sections, or <c>null</c> when it does not resolve.</param>
internal sealed record ResolvedSource(RuleSource Source, IReadOnlyList<string>? Sections);

/// <summary>Reads each source of a Rule cell at one revision.</summary>
/// <param name="git">The repository.</param>
/// <param name="revision">The commit read.</param>
internal sealed class RuleSections(IDodGit git, string revision)
{
    private const string adrDirectory = "docs/adr";
    private IReadOnlyList<string>? adrs;

    public async Task<IReadOnlyList<ResolvedSource>> ResolveAsync(string rule, CancellationToken ct)
    {
        var resolved = new List<ResolvedSource>();
        foreach (var source in RulePointer.Parse(rule))
        {
            var path = source.Adr is { } number ? await AdrAsync(number, ct) : source.Path;
            var text = path is null ? null : await git.ShowAsync(revision, path, ct);
            resolved.Add(new ResolvedSource(source, text is null ? null : source.Resolve(text)));
        }

        return resolved;
    }

    private async Task<string?> AdrAsync(string number, CancellationToken ct)
    {
        adrs ??= await git.ListAsync(revision, adrDirectory, ct);
        return adrs.FirstOrDefault(path => path.StartsWith($"{adrDirectory}/{number}-", StringComparison.Ordinal));
    }
}
