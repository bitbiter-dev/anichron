using Anichron.Tools.Releasing;
using static Anichron.Tools.Tests.Unit.Releasing.FakeRepository;

namespace Anichron.Tools.Tests.Unit.Releasing;

public sealed class ReleaseRecordTests
{
    private static ReleaseRecord Record => new("v1.0.0-beta.1", Sha(2), "change");

    [Fact]
    public void ARecord_IsReadBack_WhateverItsTextsHold()
    {
        var full = Record with
        {
            Subject = "ends --> early",
            Checked = DateTimeOffset.UnixEpoch,
            Gate = new GateOverride([new(12, "a --> b")], "<!-- release-record\n-->\n"),
            PromiseKept = true,
            Floor = new FloorOverride(new FloorReport(Sha(2), ["a"], []), "why"),
            Scenarios = new ScenarioPass(DateTimeOffset.UnixEpoch, "api@sha256:1"),
            Stack = new StackResult(DateTimeOffset.UnixEpoch, "\n-->\n", "api@sha256:1"),
            Note = new UpgradeNote("`x`"),
        };

        ReleaseRecord.Parse(full.Render()).Should().BeEquivalentTo(full);
        ReleaseRecord.Parse(full.Render().ReplaceLineEndings("\r\n"))!.Tag.Should().Be(full.Tag, "GitHub's editor saves CRLF");
    }

    [Theory]
    [InlineData("")]
    [InlineData("<!-- release-record\n{}")]
    [InlineData("<!-- release-record\n-->\n")]
    [InlineData("<!-- release-record\n{}\n-->\n")]
    [InlineData("<!-- release-record\nnull\n-->\n")]
    [InlineData("<!-- release-record\nnot json\n-->\n")]
    public void ATextWithoutARecord_IsNone(string body) => ReleaseRecord.Parse(body).Should().BeNull();

    [Fact]
    public void ARecordAfterOtherText_IsNone() => ReleaseRecord.Parse($"Hi\n{Record.Render()}").Should().BeNull();

    [Theory]
    [InlineData("--force", null)]
    [InlineData(null, "--force")]
    [InlineData(null, "00000000000000000000000000000000000000020")]
    public void ARecordOfNoReleaseTagOrCommit_IsNone(string? tag, string? commit)
    {
        var text = Record.Render()
            .Replace("\"tag\":\"v1.0.0-beta.1\"", $"\"tag\":\"{tag ?? Record.Tag}\"", StringComparison.Ordinal)
            .Replace($"\"commit\":\"{Sha(2)}\"", $"\"commit\":\"{commit ?? Record.Commit}\"", StringComparison.Ordinal);

        ReleaseRecord.Parse(text).Should().BeNull();
    }

    [Fact]
    public void ARecordWithANullText_IsNone()
        => ReleaseRecord.Parse(Record.Render().Replace("\"subject\":\"change\"", "\"subject\":null", StringComparison.Ordinal)).Should().BeNull();

    [Fact]
    public void AFreshRecord_SaysThatNothingIsDoneYet()
        => ForPeople(Record).Should().Be($"""
            - **Commit:** {Sha(2)} change
            - **On master, `CI gate` passed, images published, version free:** not yet
            - **No open `alpha` issue:** not yet
            - **Floor simulator:** not yet
            - **Testbed scenarios:** not yet
            - **Stack check:** not yet
            - **Upgrade note:** not yet

            """);

    [Fact]
    public void ACheckedRecord_SaysWhen()
        => ForPeople(Record with { Checked = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(1)) }).Should()
            .Contain("version free:** 2026-01-02 02:04 UTC\n");

    private static string ForPeople(ReleaseRecord record)
    {
        var text = record.Render();
        return text[text.IndexOf("- **Commit", StringComparison.Ordinal)..];
    }

    [Theory]
    [InlineData(0, 0, true, "")]
    [InlineData(2, 0, false, "a finding in finding-0, finding-1")]
    [InlineData(0, 2, false, "no answer to check-0, check-1")]
    [InlineData(1, 1, false, "a finding in finding-0; no answer to check-0")]
    public void AFloorReport_NamesWhatKeepsItFromPassing(int findings, int unanswered, bool passed, string text)
    {
        var report = new FloorReport(
            Sha(2), [.. Enumerable.Range(0, findings).Select(i => $"finding-{i}")], [.. Enumerable.Range(0, unanswered).Select(i => $"check-{i}")]);

        report.Passed.Should().Be(passed);
        ReleaseRecord.Describe(report).Should().Be(text);
    }

    [Fact]
    public void TheVersionOfNoReleaseTag_Stops()
        => FluentActions.Invoking(() => (Record with { Tag = "x" }).Version()).Should().Throw<ToolStopException>().WithMessage("x is no release tag");
}
