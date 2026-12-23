using Anichron.Core.Domain;
using Anichron.Worker.Crawling;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Tests.Unit.Files;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Crawling;

public sealed class FileFingerprintTests
{
    private static readonly DateTime Written = new(2026, 10, 1, 2, 3, 4, DateTimeKind.Utc);

    [Fact]
    public void Of_HeldFile_IsItsLengthAndModifiedTicks()
    {
        var fileSystem = new MockFileSystem(new Dictionary<string, MockFileData>
        {
            ["/abs/a.jpg"] = new([1, 2, 3]) { LastWriteTime = Written },
        });

        FileFingerprint.Of(FakeOriginalFiles.Held(fileSystem, "/abs/a.jpg")).Should().Be($"3:{Written.Ticks}");
    }

    [Fact]
    public void Unread_IsADashThatNoReadFileGives()
        => FileFingerprint.Unread.Should().Be("-");

    [Fact]
    public void Of_SingleFile_IsItsFilesFingerprint()
        => FileFingerprint.Of(
                new SingleFileItem("/abs/a.jpg", "a.jpg", MediaType.Image),
                new Dictionary<string, string> { ["/abs/a.jpg"] = "1:2", ["/abs/b.jpg"] = "3:4" })
            .Should().Be("1:2");

    [Fact]
    public void Of_LivePhoto_IsThePhotosThenTheVideos()
        => FileFingerprint.Of(
                new LivePhotoPairItem("/abs/a.heic", "a.heic", "/abs/a.mov", "a.mov"),
                new Dictionary<string, string> { ["/abs/a.heic"] = "1:2", ["/abs/a.mov"] = "-" })
            .Should().Be("1:2|-");
}
