using Anichron.Testing.Time;
using Anichron.Tools.HandsOn;
using Anichron.Tools.Processes;
using Anichron.Tools.Terminal;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

/// <summary><c>scripts/hands-on.sh record</c>, on a report's file.</summary>
public sealed class RecordCommandTests : IAsyncDisposable
{
    private const string First = "2026-01-01T00:01:00Z";
    private const string Second = "2026-01-01T00:02:00Z";

    private readonly ScratchDirectory folder = new(Path.GetTempPath(), "hands-on-record-");
    private readonly Timeline timeline = new();
    private readonly StringWriter output = new();
    private readonly string report;

    public RecordCommandTests() => report = Path.Combine(folder.Path, "20260101T000000Z.json");

    public async ValueTask DisposeAsync()
    {
        await timeline.DisposeAsync();
        await output.DisposeAsync();
        folder.Dispose();
    }

    private static string Result(string id, string at, string more = "")
        => $$"""{"id":"{{id}}","answer":"finding","answeredAt":"{{at}}","unknown":1{{more}}}""";

    private void Holds(params IReadOnlyList<string> results)
        => File.WriteAllText(report, $$"""{"device":"phone","mine":true,"finished":null,"results":[{{string.Join(',', results)}}]}""");

    private Task<int> RunAsync(params IReadOnlyList<string> arguments)
        => Dispatched.RunAsync(
            "hands-on",
            (seams, ct) => HandsOnTool.RunAsync(
                ["record", .. arguments],
                new ToolSeams(Substitute.For<IProcessRunner>(), folder.Path, timeline.Clock, _ => null, output, output) { Say = seams.Say },
                Substitute.For<IConsole>(),
                new FakeHandsOnGit(),
                Substitute.For<IHandsOnGitHub>(),
                ct),
            output,
            CancellationToken.None);

    private string Written() => JsonNode.Parse(File.ReadAllText(report))!.ToJsonString();

    [Fact]
    public async Task AnIssue_IsWrittenOnTheResultAnsweredThen_AndNothingElseChanges()
    {
        Holds(Result("home.anything-else", First), Result("home.anything-else", Second), Result("home.a", Second));

        (await RunAsync(report, "home.anything-else", Second, "1370")).Should().Be(0);

        Written().Should().Be(
            $$"""{"device":"phone","mine":true,"finished":null,"results":[{{Result("home.anything-else", First)}},{{Result("home.anything-else", Second, ",\"issue\":1370")}},{{Result("home.a", Second)}}]}""");
        output.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task ADroppedFinding_KeepsItsReason()
    {
        Holds(Result("home.a", First));

        (await RunAsync(report, "home.a", First, "dropped", "it works as meant")).Should().Be(0);

        Written().Should().Contain(Result("home.a", First, ",\"dropped\":\"it works as meant\""));
    }

    [Fact]
    public async Task TheLastRecord_Replaces_TheOneBefore()
    {
        Holds(Result("home.a", First));

        await RunAsync(report, "home.a", First, "12");
        await RunAsync(report, "home.a", First, "dropped", "no");
        Written().Should().Contain(Result("home.a", First, ",\"dropped\":\"no\""));

        await RunAsync(report, "home.a", First, "13");
        Written().Should().Contain(Result("home.a", First, ",\"issue\":13"));
    }

    [Theory]
    [InlineData("home.b", First, "has no result home.b answered at 2026-01-01T00:01:00Z")]
    [InlineData("home.a", Second, "has no result home.a answered at 2026-01-01T00:02:00Z")]
    [InlineData("home.twice", First, "has 2 results home.twice answered at 2026-01-01T00:01:00Z")]
    public async Task ANameThatFitsNotOneResult_Fails_AndWritesNothing(string id, string at, string said)
    {
        Holds(Result("home.a", First), Result("home.twice", First), Result("home.twice", First));
        var before = Written();

        (await RunAsync(report, id, at, "12")).Should().Be(1);

        output.ToString().Should().Be($"hands-on: {report} {said}{Environment.NewLine}");
        Written().Should().Be(before);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("#12")]
    [InlineData("twelve")]
    public async Task AnIssueThatIsNoNumber_IsRefused(string issue)
    {
        Holds(Result("home.a", First));

        (await RunAsync(report, "home.a", First, issue)).Should().Be(2);

        output.ToString().Should().Be($"hands-on: not an issue number: {issue}{Environment.NewLine}");
    }

    [Fact]
    public async Task ADropWithoutAReason_IsRefused()
    {
        Holds(Result("home.a", First));

        (await RunAsync(report, "home.a", First, "dropped", " ")).Should().Be(2);

        output.ToString().Should().Be($"hands-on: a dropped finding needs its reason{Environment.NewLine}");
    }

    [Theory]
    [InlineData("[]")]
    [InlineData(/*lang=json,strict*/ """{"results":{}}""")]
    [InlineData("not json")]
    public async Task AFileThatIsNoReport_IsNamed(string text)
    {
        await File.WriteAllTextAsync(report, text, TestContext.Current.CancellationToken);

        (await RunAsync(report, "home.a", First, "12")).Should().Be(1);

        output.ToString().Should().Be($"hands-on: {report} is not a report{Environment.NewLine}");
    }

    [Fact]
    public async Task AMissingFile_IsNamed()
    {
        (await RunAsync(report, "home.a", First, "12")).Should().Be(1);

        output.ToString().Should().Be($"hands-on: {report} is not a report{Environment.NewLine}");
    }
}
