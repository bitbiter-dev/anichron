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
            Stack = new StackResult(DateTimeOffset.UnixEpoch, "\n-->\n"),
            Note = new UpgradeNote("`x`"),
        };

        ReleaseRecord.Parse(full.Render()).Should().BeEquivalentTo(full);
        ReleaseRecord.Parse(full.Render().ReplaceLineEndings("\r\n"))!.Tag.Should().Be(full.Tag, "GitHub's editor saves CRLF");
    }

    [Theory]
    [InlineData("")]
    [InlineData("<!-- release-record\n{}")]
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
    public void TheVersionOfNoReleaseTag_Stops()
        => FluentActions.Invoking(() => (Record with { Tag = "x" }).Version()).Should().Throw<ToolStopException>().WithMessage("x is no release tag");
}
