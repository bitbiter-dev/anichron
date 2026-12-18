using Anichron.Tools.Land;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Tests.Unit.Land;

public sealed partial class AwaitedWorkflowsTests
{
    public static TheoryData<string, string> Awaited => new()
    {
        { Lander.Ci.Workflow, Lander.Ci.RootJob },
        { Lander.CodeQl.Workflow, Lander.CodeQl.RootJob },
    };

    [Theory]
    [MemberData(nameof(Awaited))]
    public void TheJobLandWaitsOn_IsOneItsWorkflowRuns(string workflow, string rootJob)
    {
        var text = File.ReadAllText(Path.Combine(RepositoryRoot(), ".github", "workflows", workflow));
        var matrixNames = MatrixName().Matches(text).Select(match => match.Groups[1].Value).ToList();

        var jobNames = JobName().Matches(text)
            .Select(match => match.Groups[1].Value)
            .SelectMany(name => name.Contains("${{ matrix.name }}", StringComparison.Ordinal)
                ? matrixNames.Select(matrix => name.Replace("${{ matrix.name }}", matrix, StringComparison.Ordinal))
                : [name]);

        jobNames.Should().Contain(rootJob, $"Lander waits on {workflow}'s job {rootJob}");
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(directory.FullName, ".github", "workflows")))
            directory = directory.Parent!;
        return directory.FullName;
    }

    [GeneratedRegex(@"^ {4}name: (.+)$", RegexOptions.Multiline)]
    private static partial Regex JobName();

    [GeneratedRegex(@"^ +- name: (.+)$", RegexOptions.Multiline)]
    private static partial Regex MatrixName();
}
