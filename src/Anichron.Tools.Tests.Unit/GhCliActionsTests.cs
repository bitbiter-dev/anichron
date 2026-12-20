using Anichron.Tools.Processes;
using Anichron.Tools.UiMutation;
using System.Globalization;

namespace Anichron.Tools.Tests.Unit;

public sealed class GhCliActionsTests : IDisposable
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private const string Checkout = "/repo/src";

    private readonly IProcessRunner runner = Substitute.For<IProcessRunner>();
    private readonly GhCli actions;
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("actions-cli-");
    private IReadOnlyList<string>? arguments;

    public GhCliActionsTests() => actions = new GhCli(runner, Checkout);

    public void Dispose() => directory.Delete(recursive: true);

    private void Answers(string output, int exitCode = 0, string error = "")
        => runner.RunAsync("gh", Arg.Do<IReadOnlyList<string>>(args => arguments = args), Checkout, Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(exitCode, output, error));

    private static DateTimeOffset At(string time) => DateTimeOffset.Parse(time, CultureInfo.InvariantCulture);

    [Fact]
    public async Task Artifacts_ListsTheRepositorysArtifactsByName()
    {
        Answers(/*lang=json,strict*/ """
            {"total_count":2,"artifacts":[
              {"id":7,"name":"ui-mutation-incremental","expired":false,"created_at":"2026-12-02T10:00:00Z",
               "workflow_run":{"id":500,"repository_id":1,"head_branch":"master","head_sha":"abc"}},
              {"id":6,"name":"ui-mutation-incremental","expired":true,"created_at":null,"workflow_run":null}]}
            """);

        (await actions.ArtifactsAsync("ui-mutation-incremental", Ct)).Should().Equal(
            new Artifact(7, "ui-mutation-incremental", false, At("2026-12-02T10:00:00Z"), new ArtifactRun(500, "master", "abc")),
            new Artifact(6, "ui-mutation-incremental", true, null, null));
        arguments.Should().Equal("api", "repos/{owner}/{repo}/actions/artifacts?name=ui-mutation-incremental&per_page=100");
    }

    [Fact]
    public async Task RunArtifacts_ListsOneRunsArtifactsByName()
    {
        Answers(/*lang=json,strict*/ """{"artifacts":[]}""");

        (await actions.RunArtifactsAsync(901, "ui-mutation-incremental", Ct)).Should().BeEmpty();
        arguments.Should().Equal("api", "repos/{owner}/{repo}/actions/runs/901/artifacts?name=ui-mutation-incremental");
    }

    [Fact]
    public async Task RunStarted_ReadsTheRunsStart()
    {
        Answers(/*lang=json,strict*/ """{"id":500,"run_started_at":"2026-12-06T03:00:01Z"}""");

        (await actions.RunStartedAsync(500, Ct)).Should().Be(At("2026-12-06T03:00:01Z"));
        arguments.Should().Equal("api", "repos/{owner}/{repo}/actions/runs/500");
    }

    [Fact]
    public async Task ARunThatNamesNoStart_StartedNever()
    {
        Answers(/*lang=json,strict*/ """{"id":500}""");

        (await actions.RunStartedAsync(500, Ct)).Should().BeNull();
    }

    [Fact]
    public async Task WorkflowRuns_ListsTheNewestRunsOfTheWorkflow()
    {
        Answers(/*lang=json,strict*/ """{"total_count":3,"workflow_runs":[{"id":903,"name":"x"},{"id":902}]}""");

        (await actions.WorkflowRunsAsync("mutation-divergence.yml", Ct)).Should().Equal(903, 902);
        arguments.Should().Equal("api", "repos/{owner}/{repo}/actions/workflows/mutation-divergence.yml/runs?per_page=20");
    }

    [Fact]
    public async Task ACallThatFails_Throws()
    {
        Answers("", 1, "HTTP 404: Not Found\n");

        await FluentActions.Awaiting(() => actions.RunStartedAsync(5, Ct)).Should().ThrowAsync<GitHubException>()
            .WithMessage("gh api repos/{owner}/{repo}/actions/runs/5 failed: HTTP 404: Not Found");
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("{}")]
    public async Task AnAnswerThatIsNoListing_Throws(string answer)
    {
        Answers(answer);

        await FluentActions.Awaiting(() => actions.ArtifactsAsync("x", Ct)).Should().ThrowAsync<GitHubException>()
            .WithMessage("gh api repos/{owner}/{repo}/actions/artifacts?name=x&per_page=100*");
    }

    [Fact]
    public async Task ANullAnswer_IsOneItCannotRead_FromAReachedGitHub()
    {
        Answers("null");

        (await FluentActions.Awaiting(() => actions.ArtifactsAsync("x", Ct)).Should().ThrowAsync<GitHubException>())
            .Which.Should().Match<GitHubException>(e => e.Error == "an answer it cannot read: null" && !e.Unreachable);
    }

    [Fact]
    public async Task AWorkflowAnswerWithoutRuns_Throws()
    {
        Answers("{}");

        await FluentActions.Awaiting(() => actions.WorkflowRunsAsync("w.yml", Ct)).Should().ThrowAsync<GitHubException>();
    }

    [Fact]
    public async Task Download_FetchesTheArtifactByItsRunAndName()
    {
        runner.RunAsync("gh", Arg.Do<IReadOnlyList<string>>(args => arguments = args), Checkout, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                File.WriteAllText(Path.Combine(directory.FullName, "stryker-incremental.json"), "{}");
                return new ProcessResult(0, "", "");
            });

        (await actions.DownloadAsync(new Artifact(7, "ui-mutation-run-42", false, null, new ArtifactRun(500, null, null)), directory.FullName, Ct))
            .Should().BeTrue();
        arguments.Should().Equal("run", "download", "500", "--name", "ui-mutation-run-42", "--dir", directory.FullName);
    }

    [Fact]
    public async Task ADownloadWithoutAReport_HoldsNone()
    {
        Answers("");

        (await actions.DownloadAsync(new Artifact(7, "x", false, null, new ArtifactRun(500, null, null)), directory.FullName, Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task ADownloadThatFails_HoldsNone()
    {
        runner.RunAsync("gh", Arg.Any<IReadOnlyList<string>>(), Checkout, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                File.WriteAllText(Path.Combine(directory.FullName, "stryker-incremental.json"), "{}");
                return new ProcessResult(1, "", "no artifact\n");
            });

        (await actions.DownloadAsync(new Artifact(7, "x", false, null, new ArtifactRun(500, null, null)), directory.FullName, Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task AnArtifactWithoutARun_CannotBeDownloaded()
    {
        (await actions.DownloadAsync(new Artifact(7, "x", false, null, null), directory.FullName, Ct)).Should().BeFalse();

        runner.ReceivedCalls().Should().BeEmpty();
    }
}
