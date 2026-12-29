using Anichron.Testing.Files;
using Anichron.Tools.Land;
using Anichron.Tools.Tests.Unit.Processes;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Tests.Unit.Land;

public sealed partial class AwaitedWorkflowsTests : IDisposable
{
    private const string jobsQuery = """[.jobs | to_entries[] | {"id": .key, "name": (.value.name // .key), "continueOnError": (.value["continue-on-error"] == true), "include": [.value.strategy.matrix.include[]?]}]""";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly ScratchDirectory directory = new(Path.GetTempPath(), "awaited-workflows-");

    public static TheoryData<string, string> Awaited => new()
    {
        { AwaitedWorkflows.Ci.Workflow, AwaitedWorkflows.Ci.RootJob },
        { AwaitedWorkflows.CodeQl.Workflow, AwaitedWorkflows.CodeQl.RootJob },
    };

    public void Dispose() => directory.Dispose();

    [Theory]
    [MemberData(nameof(Awaited))]
    public async Task TheJobLandWaitsOn_IsOneItsWorkflowRuns(string workflow, string rootJob)
    {
        var jobNames = await JobNamesAsync(RepositoryFile.Find($".github/workflows/{workflow}"));

        jobNames.Should().Contain(rootJob, $"Lander waits on {workflow}'s job {rootJob}");
    }

    [Fact]
    public async Task TheJobNames_AreEachJobsNameOrIdWithItsOwnMatrixExpanded_AndNoStepsName()
    {
        var workflow = Path.Combine(directory.Path, "workflow.yml");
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

    [Fact]
    public async Task TheJobsWhoseFailureDoesNotStopALanding_AreTheseOfCi()
    {
        var jobs = await JobsAsync(RepositoryFile.Find($".github/workflows/{AwaitedWorkflows.Ci.Workflow}"));

        jobs.Where(job => job.ContinueOnError).Select(job => job.Name).Should().BeEquivalentTo(AwaitedWorkflows.NotGatingJobs);
        jobs.Where(job => AwaitedWorkflows.MutationJobs.Any(name => job.Name.StartsWith(name, StringComparison.Ordinal))).Select(job => job.Id)
            .Should().BeEquivalentTo("mutation-targets", "mutation-project", "mutation", "ui-mutation");
        jobs.Should().ContainSingle(job => job.Id == "gate").Which.Name.Should().Contain($"|| '{AwaitedWorkflows.GateJob}'");
    }

    private static async Task<List<string>> JobNamesAsync(string workflow)
        => [.. (await JobsAsync(workflow))
            .SelectMany(job => job.Include.Count == 0
                ? [job.Name]
                : job.Include.Select(entry => MatrixValue().Replace(job.Name, value => entry[value.Groups[1].Value].ToString())))];

    private static async Task<List<Job>> JobsAsync(string workflow)
    {
        await using var runner = new BoundedRunner();
        var read = await runner.RunAsync(
            "yq", ["-o=json", jobsQuery, workflow], Path.GetDirectoryName(workflow)!, TestContext.Current.CancellationToken);
        read.ExitCode.Should().Be(0, read.StandardError);

        return JsonSerializer.Deserialize<List<Job>>(read.StandardOutput, Json)!;
    }

    [GeneratedRegex(@"\$\{\{ matrix\.([\w-]+) \}\}")]
    private static partial Regex MatrixValue();

    private sealed record Job(string Id, string Name, bool ContinueOnError, List<Dictionary<string, JsonElement>> Include);
}
