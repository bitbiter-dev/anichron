using Anichron.Tools.Processes;

namespace Anichron.Tools.Tests.Unit;

public sealed class IssueEventsTests
{
    private const string Root = "/repo";

    private readonly IProcessRunner runner = Substitute.For<IProcessRunner>();
    private IReadOnlyList<string>? arguments;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateTimeOffset At(int day) => new(2026, 1, day, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Events_AreEveryPagesEvents_WithTheLabelTheyName()
    {
        runner.RunAsync("gh", Arg.Do<IReadOnlyList<string>>(args => arguments = args), Root, Arg.Any<CancellationToken>())
            .Returns(new ProcessResult(0, /*lang=json*/ """
                [{"event":"labeled","label":{"name":"ready-for-agent","color":"0e8a16"},"created_at":"2026-01-01T00:00:00Z"},
                 {"event":"closed","created_at":"2026-01-02T00:00:00Z","actor":{"login":"mira"}}]
                [{"event":"unlabeled","label":{"name":"bug"},"created_at":"2026-01-03T00:00:00Z"}]
                """, ""));

        var events = await IssueEvents.ReadAsync(new GhCli(runner, Root), 5, Ct);

        events.Should().Equal(
            new IssueEvent("labeled", At(1), "ready-for-agent"),
            new IssueEvent("closed", At(2), null),
            new IssueEvent("unlabeled", At(3), "bug"));
        arguments.Should().Equal("api", "--paginate", "repos/{owner}/{repo}/issues/5/events?per_page=100");
    }
}
