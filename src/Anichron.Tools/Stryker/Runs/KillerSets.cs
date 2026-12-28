using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Stryker.Runs;

/// <summary>Which tests one file's detected mutants depend on.</summary>
/// <param name="Source">The <see cref="Hash"/> of the text that was mutated.</param>
/// <param name="Sets">
/// Each set holds the test files, relative to the checkout, that killed one mutant. A set that contains another is left
/// out. Of a timed-out mutant, which names no killer, each covering file is a set; an empty set stands for a mutant that
/// names no test at all.
/// </param>
internal sealed record KillerSets(string Source, IReadOnlyList<IReadOnlyList<string>> Sets)
{
    /// <summary>The hash a source file is recognised by.</summary>
    /// <param name="source">Its text.</param>
    public static string Hash(string source) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(source)));

    /// <summary>The file of each test of <paramref name="report"/>, by the test's id.</summary>
    /// <param name="report">A backend run's report.</param>
    /// <param name="name">A reported file's path from the checkout.</param>
    public static IReadOnlyDictionary<string, string> TestFiles(StrykerReport report, Func<string, string> name)
        => ReportJoin.TestFiles(report)
            .SelectMany(file => ReportJoin.Tests(file.Value).Select(test => (Id: test["id"]!.ToString(), File: name(file.Key))))
            .ToDictionary(test => test.Id, test => test.File, StringComparer.Ordinal);

    /// <summary>The killer sets of <paramref name="file"/>.</summary>
    /// <param name="file">A reported file's object.</param>
    /// <param name="testFiles">The file of each test, by its id.</param>
    public static KillerSets Of(JsonNode file, IReadOnlyDictionary<string, string> testFiles)
    {
        var sets = StrykerReport.Mutants(file)
            .Where(mutant => Tally.IsDetected(StrykerReport.Status(mutant)))
            .SelectMany(SetsOf)
            .DistinctBy(set => string.Join('\n', set))
            .ToList();
        return new KillerSets(
            Hash(file["source"]!.ToString()),
            [.. sets.Where(set => !sets.Exists(other => other.Length < set.Length && !other.Except(set).Any()))]);

        IEnumerable<string[]> SetsOf(JsonNode mutant)
        {
            if (FilesOf(mutant["killedBy"]) is [_, ..] killers)
                return [killers];
            return FilesOf(mutant["coveredBy"]) is [_, ..] covering ? covering.Select(test => new[] { test }) : [[]];
        }

        string[] FilesOf(JsonNode? tests)
            => [.. (tests as JsonArray ?? []).Select(test => testFiles[test!.ToString()]).Distinct().Order(StringComparer.Ordinal)];
    }
}
