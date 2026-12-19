using System.Text.RegularExpressions;

namespace Anichron.Tools.Dod;

/// <summary>What part of its file a Rule source points to.</summary>
internal enum RulePart
{
    Whole = 0,
    Named = 1,
    Intro = 2,
    Header = 3,
}

/// <summary>
/// One source of a Definition of Done row's Rule cell: a file, and the sections of it the cell names.
/// </summary>
/// <param name="Text">The source as the cell writes it.</param>
/// <param name="Path">The file's path, or <c>null</c> for an ADR or a source that names no file.</param>
/// <param name="Adr">The ADR's number.</param>
/// <param name="Names">The quoted names, each group nested in the one before, a group's names siblings.</param>
/// <param name="Part">What the source points to.</param>
internal sealed record RuleSource(
    string Text, string? Path, string? Adr, IReadOnlyList<IReadOnlyList<string>> Names, RulePart Part)
{
    /// <summary>The sections of <paramref name="file"/> the source points to, or <c>null</c> when one is not there.</summary>
    /// <param name="file">The file's text.</param>
    public IReadOnlyList<string>? Resolve(string file)
    {
        if (Path is null && Adr is null)
            return null;
        var lines = MarkdownLines.Of(file);
        return Part switch
        {
            RulePart.Named => lines.Sections(Names),
            RulePart.Intro => [lines.Intro()],
            RulePart.Header => lines.Header() is { } header ? [header] : null,
            _ => [file],
        };
    }
}

/// <summary>
/// Reads a Rule cell as the Definition of Done writes it: sources split on <c>;</c>, each a path in backticks,
/// <c>CLAUDE.md</c>, <c>README.md</c> or <c>ADR NNNN</c>. Quoted names nest left to right, <c>"A" and "B"</c> are
/// siblings, and a name matches the first heading or bold lead-in starting with it; <c>intro</c>, a script's
/// <c>header</c>, or any other prose (the whole file) (<see cref="RulePart"/>).
/// </summary>
internal static partial class RulePointer
{
    /// <summary>The sources of a Rule cell, in order.</summary>
    /// <param name="rule">The cell.</param>
    public static IReadOnlyList<RuleSource> Parse(string rule)
        => [.. Split(rule).SelectMany(part => AdrList().Split(part)).Select(text => Source(text.Trim()))];

    private static IEnumerable<string> Split(string rule)
    {
        var start = 0;
        var quoted = false;
        for (var i = 0; i < rule.Length; i++)
        {
            if (rule[i] == '"')
            {
                quoted = !quoted;
            }
            else if (rule[i] == ';' && !quoted)
            {
                yield return rule[start..i];
                start = i + 1;
            }
        }

        yield return rule[start..];
    }

    private static RuleSource Source(string text)
    {
        var match = SourceToken().Match(text);
        if (!match.Success)
            return new RuleSource(text, null, null, [], RulePart.Whole);

        var rest = match.Groups["rest"].Value;
        var path = match.Groups["path"].Success ? match.Groups["path"].Value : null;
        var adr = match.Groups["adr"].Success ? match.Groups["adr"].Value : null;
        var names = Names(rest);
        var part = names.Count > 0
            ? RulePart.Named
            : rest.Trim(' ', ',') switch
            {
                "intro" => RulePart.Intro,
                "header" => RulePart.Header,
                _ => RulePart.Whole,
            };
        return new RuleSource(text, path, adr, names, part);
    }

    private static List<IReadOnlyList<string>> Names(string rest)
    {
        var groups = new List<List<string>>();
        var end = 0;
        foreach (Match name in QuotedName().Matches(rest))
        {
            var between = rest[end..name.Index].Trim();
            if (groups.Count > 0 && between.EndsWith("and", StringComparison.Ordinal))
                groups[^1].Add(name.Groups[1].Value);
            else
                groups.Add([name.Groups[1].Value]);
            end = name.Index + name.Length;
        }

        return [.. groups];
    }

    [GeneratedRegex(@",\s*(?=ADR \d{4}\b)")]
    private static partial Regex AdrList();

    [GeneratedRegex(@"^(?:`(?<path>[^`]+)`|(?<path>CLAUDE\.md|README\.md)|ADR (?<adr>\d{4}))(?<rest>.*)$")]
    private static partial Regex SourceToken();

    [GeneratedRegex("\"([^\"]+)\"")]
    private static partial Regex QuotedName();
}
