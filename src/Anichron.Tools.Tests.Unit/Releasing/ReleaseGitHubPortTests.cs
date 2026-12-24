using Anichron.Tools.Processes;
using Anichron.Tools.Releasing;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Releasing;

public sealed class ReleaseGitHubPortTests
{
    /// <summary>The ruleset as GitHub answers it, shortened.</summary>
    public const string Ruleset = /*lang=json,strict*/ """
        {"id":3,"name":"Release tags","target":"tag","source_type":"Repository","enforcement":"active",
         "conditions":{"ref_name":{"exclude":[],"include":["refs/tags/v*"]}},
         "rules":[{"type":"creation"},{"type":"update"},{"type":"deletion"}],
         "bypass_actors":[{"actor_id":5,"actor_type":"RepositoryRole","bypass_mode":"always"}],"current_user_can_bypass":"always"}
        """;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly Dictionary<string, ProcessResult> answers = [];
    private readonly ScriptedRunner runner;
    private readonly ReleaseGitHubPort gitHub;
    private string? file;

    public ReleaseGitHubPortTests()
    {
        runner = new ScriptedRunner(call =>
        {
            if (File.Exists(call.Arguments[^1]))
                file = File.ReadAllText(call.Arguments[^1]);
            return answers.FirstOrDefault(answer => call.Line.StartsWith(answer.Key, StringComparison.Ordinal)).Value
                ?? throw new InvalidOperationException($"unexpected call: {call.Line}");
        });
        gitHub = new ReleaseGitHubPort(new GhCli(runner, "/repo"));
    }

    private void Answer(string call, string output) => answers[$"gh {call}"] = ScriptedRunner.Ok(output);

    private void Fails(string call, string error) => answers[$"gh {call}"] = new ProcessResult(1, "", $"{error}\n");

    [Fact]
    public async Task Rulesets_AreReadOneByOne_WithTheirRules()
    {
        Answer("api repos/{owner}/{repo}/rulesets?targets=tag", /*lang=json,strict*/ """[{"id":3,"name":"Release tags"},{"id":4,"name":"x"}]""");
        Answer("api repos/{owner}/{repo}/rulesets/3", Ruleset);
        Answer("api repos/{owner}/{repo}/rulesets/4", /*lang=json,strict*/ """{"target":"tag","enforcement":"disabled"}""");

        (await gitHub.RulesetsAsync(Ct)).Select(ruleset => ruleset.ProtectsReleases).Should().Equal(true, false);
    }

    [Fact]
    public async Task OpenRecords_AreTheOpenIssuesWithTheLabel()
    {
        Answer("issue list --label release-record --state open --json number,url,body", /*lang=json,strict*/ """[{"number":7,"url":"u","body":"b"}]""");

        (await gitHub.OpenRecordsAsync(Ct)).Should().Equal(new RecordIssue(7, "u", "b"));
    }

    [Fact]
    public async Task OpenRecord_GivesTheIssueItsLabel_AndReadsItsNumber()
    {
        Answer("issue create --title Release v1 --label release-record --body-file ", "https://github.test/issues/7\n");

        (await gitHub.OpenRecordAsync("Release v1", "text", Ct)).Should().Be(new RecordIssue(7, "https://github.test/issues/7", "text"));
        file.Should().Be("text");
    }

    [Fact]
    public async Task OpenRecord_WithoutAnIssue_Stops()
    {
        Answer("issue create", "nothing\n");

        await FluentActions.Awaiting(() => gitHub.OpenRecordAsync("x", "", Ct))
            .Should().ThrowAsync<ToolStopException>().WithMessage("gh issue create named no issue: nothing");
    }

    [Fact]
    public async Task EditRecord_ReplacesTheBody()
    {
        Answer("issue edit 7 --body-file ", "");

        await gitHub.EditRecordAsync(7, "new", Ct);

        file.Should().Be("new");
    }

    [Theory]
    [InlineData(true, "completed")]
    [InlineData(false, "not planned")]
    public async Task CloseRecord_SaysWhy(bool completed, string reason)
    {
        Answer("issue close 7", "");

        await gitHub.CloseRecordAsync(7, completed, Ct);

        runner.Calls.Single().Arguments.Should().Equal("issue", "close", "7", "--reason", reason);
    }

    [Fact]
    public async Task Gate_IsTheNewestCheck()
    {
        Answer(
            "api repos/{owner}/{repo}/commits/abc/check-runs?check_name=CI%20gate",
            /*lang=json,strict*/ """
            {"total_count":2,"check_runs":[
              {"status":"completed","conclusion":"failure","started_at":"2026-01-02T00:00:00Z"},
              {"status":"completed","conclusion":"success","started_at":"2026-01-01T00:00:00Z"}]}
            """);

        (await gitHub.GateAsync("abc", Ct))!.Conclusion.Should().Be("failure");
    }

    [Fact]
    public async Task Gate_WithoutACheck_IsNone()
    {
        Answer("api", /*lang=json,strict*/ """{"check_runs":[]}""");

        (await gitHub.GateAsync("abc", Ct)).Should().BeNull();
    }

    [Fact]
    public async Task OpenIssues_AreAllOfTheLabel()
    {
        Answer("issue list --label alpha --state open --limit 1000 --json number,title", /*lang=json,strict*/ """[{"number":12,"title":"t"}]""");

        (await gitHub.OpenIssuesAsync("alpha", Ct)).Should().Equal(new GateIssue(12, "t"));
    }

    [Fact]
    public async Task Release_IsRead_DraftsIncluded()
    {
        Answer("release view v1 --json isDraft,body,url", /*lang=json,strict*/ """{"isDraft":true,"body":"b","url":"u"}""");

        (await gitHub.ReleaseAsync("v1", Ct)).Should().Be(new ReleaseView(true, "b", "u"));
    }

    [Fact]
    public async Task Release_NotThere_IsNone_ButAnotherErrorStops()
    {
        Fails("release view v1", "release not found");
        Fails("release view v2", "HTTP 403");

        (await gitHub.ReleaseAsync("v1", Ct)).Should().BeNull();
        await FluentActions.Awaiting(() => gitHub.ReleaseAsync("v2", Ct)).Should().ThrowAsync<GitHubException>();
    }

    [Fact]
    public async Task NewestPublished_LeavesDraftsOut()
    {
        Answer("release list --exclude-drafts --limit 1 --json tagName", /*lang=json,strict*/ """[{"tagName":"v1"}]""");

        (await gitHub.NewestPublishedAsync(Ct)).Should().Be("v1");

        Answer("release list --exclude-drafts --limit 1 --json tagName", "[]");
        (await gitHub.NewestPublishedAsync(Ct)).Should().BeNull();
    }

    [Fact]
    public async Task Run_IsTheReleaseWorkflowsNewestOfTheTag()
    {
        const string call = "run list --workflow release.yml --branch v1 --event push --limit 1 --json databaseId,status,conclusion,url";
        Answer(call, /*lang=json,strict*/ """[{"databaseId":5,"status":"in_progress","conclusion":"","url":"u"}]""");

        (await gitHub.RunAsync("v1", Ct)).Should().Be(new ReleaseRun(5, "in_progress", "", "u"));

        Answer(call, "[]");
        (await gitHub.RunAsync("v1", Ct)).Should().BeNull();
    }

    [Fact]
    public async Task FailedLog_IsWhatTheFailedStepsPrinted()
    {
        Answer("run view 5 --log-failed", "why\n");

        (await gitHub.FailedLogAsync(5, Ct)).Should().Be("why\n");
    }

    [Fact]
    public async Task Publish_TakesTheNotesInTheSameCall()
    {
        Answer("release edit v1 --verify-tag --draft=false --notes-file ", "");

        await gitHub.PublishAsync("v1", "notes", Ct);

        file.Should().Be("notes");
        runner.Calls.Should().ContainSingle();
    }
}
