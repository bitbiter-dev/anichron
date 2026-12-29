using Anichron.Tools.HandsOn;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

public sealed class RunReportTests : IDisposable
{
    private readonly ScratchDirectory folder = new(Path.GetTempPath(), "hands-on-reports-");

    public void Dispose() => folder.Dispose();

    [Fact]
    public async Task ADevicesReports_AreItsJsonFiles_OldestFirst()
    {
        var phone = Path.Combine(folder.Path, "phone");
        Directory.CreateDirectory(Path.Combine(phone, "20260102T000000Z"));
        foreach (var day in new[] { "02", "01" })
            await File.WriteAllTextAsync(Path.Combine(phone, $"202601{day}T000000Z.json"), HandsOnFixture.Unfinished(day: day), TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(phone, "notes.txt"), "not a report", TestContext.Current.CancellationToken);

        var reports = new ReportFolder(folder.Path);

        reports.Of("phone").Select(report => report.Started).Should().Equal("2026-01-01T00:00:00Z", "2026-01-02T00:00:00Z");
        reports.Of("laptop").Should().BeEmpty();
    }

    [Theory]
    [InlineData("{\"results\":[", "?*")]
    [InlineData("", "?*")]
    [InlineData(/*lang=json,strict*/ """{"results":[],"results":[]}""", "*results*")]
    [InlineData("null", "it holds no list of results")]
    [InlineData("[]", "it holds no list of results")]
    [InlineData("{}", "it holds no list of results")]
    [InlineData(/*lang=json,strict*/ """{"results":{}}""", "it holds no list of results")]
    [InlineData(/*lang=json,strict*/ """{"results":[{"id":"a"},null]}""", "it holds no list of results")]
    [InlineData(/*lang=json,strict*/ """{"results":[{"id":"a"},{}]}""", "it holds no list of results")]
    [InlineData(/*lang=json,strict*/ """{"results":[{"id":1}]}""", "it holds no list of results")]
    public async Task ADamagedReport_StopsWithItsFile(string text, string reason)
    {
        var phone = Path.Combine(folder.Path, "phone");
        Directory.CreateDirectory(phone);
        var file = Path.Combine(phone, "1.json");
        await File.WriteAllTextAsync(file, text, TestContext.Current.CancellationToken);

        FluentActions.Invoking(() => new ReportFolder(folder.Path).Of("phone"))
            .Should().Throw<ToolStopException>().WithMessage($"the report {file} is damaged: {reason}");
    }

    private const string At = "2026-01-01T00:01:00Z";

    private static string Finding(string id, string more = "", string at = At)
        => $$"""{"id":"{{id}}","answer":"finding","answeredAt":"{{at}}"{{more}}}""";

    private RunReport Open(params IReadOnlyList<string> results)
    {
        var file = Path.Combine(folder.Path, "open.json");
        File.WriteAllText(file, $$"""{"results":[{{string.Join(',', results)}}]}""");
        return RunReport.Load(file);
    }

    private static IEnumerable<string> Recorded(RunReport report)
        => RunReport.Load(report.Path).Results.Select(result => $"{result.Id} {result.Issue} {result.Dropped}");

    [Fact]
    public void WhatWasRecordedWhileARunHasTheReportOpen_IsKept()
    {
        var open = Open(
            Finding("a.new"),
            Finding("a.dropped", ",\"issue\":1"),
            Finding("a.moved", ",\"dropped\":\"meant\""),
            Finding("a.twice", ",\"verifies\":\"1\""),
            Finding("a.twice", ",\"verifies\":\"2\""),
            Finding("a.anything-else"),
            Finding("a.anything-else", at: "2026-01-01T00:02:00Z"));
        RunReport.Load(open.Path).Record("a.new", At, 7, null);
        RunReport.Load(open.Path).Record("a.dropped", At, null, "no");
        RunReport.Load(open.Path).Record("a.moved", At, 8, null);
        RunReport.Load(open.Path).Record("a.anything-else", "2026-01-01T00:02:00Z", 9, null);

        open.Finish("2026-01-01T00:10:00Z");

        Recorded(open).Should().Equal("a.new 7 ", "a.dropped  no", "a.moved 8 ", "a.twice  ", "a.twice  ", "a.anything-else  ", "a.anything-else 9 ");
        RunReport.Load(open.Path).IsFinished.Should().BeTrue();
    }

    [Fact]
    public void WhatWasRecordedOnOneOfTwoVerifyingAnswers_StaysOnThatOne()
    {
        var file = Open(Finding("a.twice", ",\"verifies\":\"1\""), Finding("a.twice", ",\"verifies\":\"2\"")).Path;
        var open = RunReport.Load(file);
        File.WriteAllText(file, $$"""{"results":[{{Finding("a.twice", ",\"verifies\":\"1\"")}},{{Finding("a.twice", ",\"verifies\":\"2\",\"issue\":7")}}]}""");

        open.Save();

        Recorded(open).Should().Equal("a.twice  ", "a.twice 7 ");
    }

    [Fact]
    public void AnAnswerGivenAnew_TakesNothingRecordedOnTheOldOne()
    {
        var open = Open(Finding("a.1"));
        RunReport.Load(open.Path).Record("a.1", At, 7, null);

        open.Replace(open.Results.Single(), new Result(JsonNode.Parse(Finding("a.1", at: "2026-01-01T00:03:00Z"))!.AsObject()));

        Recorded(open).Should().Equal("a.1  ");
    }

    [Fact]
    public void AReportDamagedWhileARunHasItOpen_IsNotOverwritten()
    {
        var open = Open(Finding("a.1"));
        File.WriteAllText(open.Path, "{");

        FluentActions.Invoking(open.Save).Should().Throw<ToolStopException>().WithMessage($"the report {open.Path} is damaged: *");
        File.ReadAllText(open.Path).Should().Be("{");
    }

    [Fact]
    public void AReportDeletedWhileARunHasItOpen_IsWrittenAgain()
    {
        var open = Open(Finding("a.1"));
        File.Delete(open.Path);

        open.Save();

        Recorded(open).Should().Equal("a.1  ");
    }

    [Fact]
    public void OfSeveralDoneAreas_EachIsDone_AndNoOther()
    {
        var report = new RunReport("report.json", JsonNode.Parse("""{"areasDone":["session","home"]}""")!.AsObject());

        report.IsAreaDone("session").Should().BeTrue();
        report.IsAreaDone("home").Should().BeTrue();
        report.IsAreaDone("search").Should().BeFalse();
    }
}
