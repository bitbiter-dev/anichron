using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Tests.Unit.Files;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class VideoInputTests
{
    [Fact]
    public void Arguments_PinTheDemuxerAndAllowOnlyFilesBeforeTheInput()
        => new VideoInput("/proc/7/fd/12", "avi").Arguments.Should().Equal(
            "-f", "avi", "-protocol_whitelist", "file", "-i", "/proc/7/fd/12");

    [Theory]
    [InlineData("/abs/clip.MOV", "mov")]
    [InlineData("/abs/clip.mp4", "mov")]
    [InlineData("/abs/clip.m4v", "mov")]
    [InlineData("/abs/clip.avi", "avi")]
    public void Of_HeldVideo_IsItsProcessPathReadWithItsFormatsDemuxer(string path, string demuxer)
    {
        var fileSystem = new MockFileSystem(new Dictionary<string, MockFileData> { [path] = new([1]) });

        VideoInput.Of(FakeOriginalFiles.Held(fileSystem, path), path).Should().Be(new VideoInput($"/proc/held{path}", demuxer));
    }
}
