using Anichron.Tools.HandsOn;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

public sealed class BlockingStatusTests : IDisposable
{
    private const string Now = "c2";
    private const string Before = "c1";

    private readonly ScratchDirectory folder = new(Path.GetTempPath(), "blocking-status-");
    private readonly FakeHandsOnGit git = new();

    public BlockingStatusTests()
    {
        git.Checks[Before] = HandsOnFixture.Files().AtCommit(Before);
        git.Checks[Now] = HandsOnFixture.Files().AtCommit(Now);
    }

    public void Dispose() => folder.Dispose();

    private static string Answered(string id, string action, string see, string answer, string more = "")
        => $$"""{"id":"{{id}}","do":"{{action}}","see":"{{see}}","answer":"{{answer}}"{{more}}}""";

    private void Report(string device, params string[] results)
    {
        Directory.CreateDirectory(Path.Combine(folder.Path, device));
        var build = $$$"""{"api":{"revision":"{{{Before}}}"},"worker":{"revision":"{{{Before}}}"}}""";
        File.WriteAllText(
            Path.Combine(folder.Path, device, "1.json"),
            $$"""{"os":"secret os","browser":"secret browser","build":{{build}},"finished":"2026-01-01T00:00:00Z","results":[{{string.Join(',', results)}}]}""");
    }

    private Task<BlockingStatus> ReadAsync(string revision = Now)
        => BlockingStatus.ReadAsync(revision, new ReportFolder(folder.Path), new CheckArchive(git), TestContext.Current.CancellationToken);

    [Fact]
    public async Task EachDevice_HasItsPassedCount_AndItsOtherBlockingChecksByState()
    {
        var files = HandsOnFixture.Files();
        files.StepsOf("home").Add(JsonNode.Parse("""{"do":"Do home C.","checks":[{"id":"home.c","see":"Home C.","devices":["phone"],"blocking":true}]}"""));
        files.StepsOf("home").Add(JsonNode.Parse("""{"do":"Do home D.","checks":[{"id":"home.d","see":"Home D.","devices":["phone"],"blocking":true}]}"""));
        files.StepsOf("home").Add(JsonNode.Parse("""{"do":"Do home E.","checks":[{"id":"home.e","see":"Home E.","devices":["phone"],"blocking":true}]}"""));
        git.Checks[Before] = files.AtCommit(Before);
        files.CheckOf("home", 1)["refs"] = new JsonArray("#9");
        git.Checks[Now] = files.AtCommit(Now);
        Report(
            "phone",
            Answered("session.a", "Do A.", "Check A.", "ok"),
            Answered("session.b", "Do B.", "Check B.", "finding"),
            Answered("home.b", "Do home B.", "Home B.", "ok"),
            Answered("home.c", "Do home C.", "Home C.", "finding", ""","finding":"a secret","images":["secret.png"]"""),
            Answered("home.d", "Do home D.", "Home D.", "skip", ""","reason":"a secret" """));

        var status = await ReadAsync();

        status.Text.Should().Be(
            """
            **Blocking hands-on checks at c2**

            ### Phone

            1 of 5 passed.

            - **Open finding** (1): `home.c`
            - **Outdated** (1): `home.b`
            - **Unanswered** (2): `home.d`, `home.e`

            ### Laptop

            0 of 2 passed.

            - **Unanswered** (2): `session.a`, `session.c`

            """);
        status.HasPassed.Should().BeFalse();
    }

    [Fact]
    public async Task WithEveryBlockingCheckPassedOnEveryDevice_ItHasPassed()
    {
        Report("phone", Answered("session.a", "Do A.", "Check A.", "ok"), Answered("home.b", "Do home B.", "Home B.", "finding", ""","dropped":"as designed" """));
        Report("laptop", Answered("session.a", "Do A.", "Check A.", "ok"), Answered("session.c", "Do C.", "Check C.", "ok"));

        var status = await ReadAsync();

        status.Text.Should().Be(
            """
            **Blocking hands-on checks at c2**

            ### Phone

            2 of 2 passed.

            ### Laptop

            2 of 2 passed.

            """);
        status.HasPassed.Should().BeTrue();
        git.Calls.Should().Equal("checks c2", "checks c1");
    }

    [Fact]
    public async Task OneDeviceWithAnOpenCheck_IsEnoughNotToPass()
    {
        Report("laptop", Answered("session.a", "Do A.", "Check A.", "ok"), Answered("session.c", "Do C.", "Check C.", "ok"));

        (await ReadAsync()).HasPassed.Should().BeFalse();
    }

    [Fact]
    public async Task ACommitGitDoesNotHave_StopsIt()
        => await FluentActions.Awaiting(() => ReadAsync("gone")).Should().ThrowAsync<ToolStopException>().WithMessage("git has no commit gone");

    [Fact]
    public async Task ACommitWhoseChecksCannotBeRead_StopsIt_WithTheReason()
    {
        git.Checks["old"] = new CommittedChecks("old", "", new Dictionary<string, string>());

        await FluentActions.Awaiting(() => ReadAsync("old")).Should().ThrowAsync<ToolStopException>().WithMessage("cannot read the checks at old: checks.json cannot be read: *");
    }
}
