using System.Text.RegularExpressions;

namespace Anichron.Tools.Verification;

/// <summary>Which tests a changed file concerns.</summary>
internal static partial class UnitTests
{
    /// <summary>The check that runs a unit test project.</summary>
    public const string Check = "test";

    /// <summary>The check that runs the integration tests.</summary>
    public const string Integration = "integration";

    /// <summary>In <see cref="Area.Tests"/>: those of the changed file's project and of every project built from it.</summary>
    public const string Dependents = "dependents";

    /// <summary>In <see cref="Area.Tests"/>: every one.</summary>
    public const string All = "*";

    private const string integrationTests = "src/Anichron.Tests.Integration";

    /// <summary>The unit test projects a change selects, in order.</summary>
    /// <param name="table">The areas.</param>
    /// <param name="root">The checkout.</param>
    /// <param name="files">The changed files.</param>
    public static IReadOnlyList<string> Of(VerificationTable table, string root, IReadOnlyList<string> files)
    {
        var src = Path.Combine(root, "src");
        var named = files.SelectMany(file => table.Areas.Where(area => area.Holds(file)).SelectMany(area => area.Tests).Select(tests => (file, tests))).ToList();
        if (named.Exists(name => name.tests == All))
            return ProjectReferences.UnitTests(src);
        var projects = named.Where(name => name.tests == Dependents).Select(name => name.file.Split('/')[1]).ToHashSet();
        return [.. ProjectReferences.UnitTestsOf(src, projects)
            .Union(named.Select(name => name.tests).Where(tests => tests != Dependents))
            .Order(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Whether a changed C# file declares a type the integration tests name, or has a member only they cover. It errs
    /// towards yes, which costs a line.
    /// </summary>
    /// <param name="root">The checkout.</param>
    /// <param name="files">The changed files.</param>
    public static bool ReachIntegration(string root, IReadOnlyList<string> files)
    {
        var texts = files.Where(file => file.EndsWith(".cs", StringComparison.Ordinal)).Select(file => Path.Combine(root, file))
            .Where(File.Exists).Select(File.ReadAllText).ToList();
        if (texts.Exists(text => OnlyIntegrationCovers().IsMatch(text)))
            return true;
        var declared = texts.SelectMany(text => Declared().Matches(text)).Select(match => match.Groups[1].Value).ToHashSet();
        return declared.Count > 0 && Directory.EnumerateFiles(Path.Combine(root, integrationTests), "*.cs", SearchOption.AllDirectories)
            .Any(test => Word().Matches(File.ReadAllText(test)).Any(word => declared.Contains(word.Value)));
    }

    [GeneratedRegex(@"\b(?:class|struct|interface|enum|record)\s+(?!class\b|struct\b)(\w+)")]
    private static partial Regex Declared();

    [GeneratedRegex(@"//\s*Stryker\s+disable\s+all\b")]
    private static partial Regex OnlyIntegrationCovers();

    [GeneratedRegex(@"\w+")]
    private static partial Regex Word();
}
