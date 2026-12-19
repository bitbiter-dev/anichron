using Anichron.Tools.Land;
using Anichron.Tools.Tests.Unit.Processes;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Tests.Unit.Land;

public sealed partial class AwaitedWorkflowsTests : IDisposable
{
    private const string jobsQuery = """[.jobs | to_entries[] | {"name": (.value.name // .key), "include": [.value.strategy.matrix.include[]?]}]""";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("awaited-workflows-");

    public static TheoryData<string, string> Awaited => new()
    {
        { Lander.Ci.Workflow, Lander.Ci.RootJob },
        { Lander.CodeQl.Workflow, Lander.CodeQl.RootJob },
    };

    public void Dispose() => directory.Delete(recursive: true);

    [Theory]
    [MemberData(nameof(Awaited))]
    public async Task TheJobLandWaitsOn_IsOneItsWorkflowRuns(string workflow, string rootJob)
    {
        var jobNames = await JobNamesAsync(Path.Combine(RepositoryRoot(), ".github", "workflows", workflow));

        jobNames.Should().Contain(rootJob, $"Lander waits on {workflow}'s job {rootJob}");
    }

    [Fact]
    public async Task TheJobNames_AreEachJobsNameOrIdWithItsOwnMatrixExpanded_AndNoStepsName()
    {
        var workflow = Path.Combine(directory.FullName, "workflow.yml");
        await File.WriteAllTextAsync(workflow, """
            name: Sample
            on: push
            jobs:
              analyze:
                name: Analyze (${{ matrix.name }} on ${{ matrix.os }})
                runs-on: ubuntu-latest
                strategy:
                  matrix:
                    include:
                      - name: C#
                        os: linux
                      - name: TypeScript
                        os: mac
                steps:
                  - name: Build
                    run: dotnet build
              plain:
                name: Plain
                runs-on: ubuntu-latest
                steps:
                  - name: Test
                    run: dotnet test
              unnamed:
                runs-on: ubuntu-latest
                steps:
                  - run: true
            """, TestContext.Current.CancellationToken);

        (await JobNamesAsync(workflow)).Should().Equal("Analyze (C# on linux)", "Analyze (TypeScript on mac)", "Plain", "unnamed");
    }

    private static async Task<List<string>> JobNamesAsync(string workflow)
    {
        var read = await new BoundedRunner().RunAsync(
            "yq", ["-o=json", jobsQuery, workflow], Path.GetDirectoryName(workflow)!, TestContext.Current.CancellationToken);
        read.ExitCode.Should().Be(0, read.StandardError);

        return [.. JsonSerializer.Deserialize<List<Job>>(read.StandardOutput, Json)!
            .SelectMany(job => job.Include.Count == 0
                ? [job.Name]
                : job.Include.Select(entry => MatrixValue().Replace(job.Name, value => entry[value.Groups[1].Value].ToString())))];
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(directory.FullName, ".github", "workflows")))
            directory = directory.Parent!;
        return directory.FullName;
    }

    [GeneratedRegex(@"\$\{\{ matrix\.([\w-]+) \}\}")]
    private static partial Regex MatrixValue();

    private sealed record Job(string Name, List<Dictionary<string, JsonElement>> Include);
}
