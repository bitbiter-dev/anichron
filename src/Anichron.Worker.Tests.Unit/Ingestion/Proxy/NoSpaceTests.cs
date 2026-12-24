using Anichron.Worker.Ingestion.Proxy;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class NoSpaceTests
{
    [Theory]
    [InlineData(28, true)]
    [InlineData(122, true)]
    [InlineData(5, false)]
    public void Is_AnIOException_MatchesTheNoSpaceAndQuotaErrors(int error, bool matches)
        => NoSpace.Is(new IOException("write failed", error)).Should().Be(matches);

    [Fact]
    public void Is_AnIOExceptionSubclass_MatchesByItsError()
        => NoSpace.Is(new DirectoryNotFoundException("gone") { HResult = 28 }).Should().BeTrue();

    [Fact]
    public void Is_AnotherExceptionWithTheSameCode_DoesNotMatch()
        => NoSpace.Is(new InvalidOperationException("other") { HResult = 28 }).Should().BeFalse();

    [Theory]
    [InlineData(228, "", true)]
    [InlineData(134, "", false)]
    [InlineData(1, "", false)]
    [InlineData(1, "[out#0/mp4] Error writing trailer: No space left on device", true)]
    [InlineData(134, "av_interleaved_write_frame(): Disk quota exceeded", true)]
    [InlineData(1, "Invalid data found when processing input", false)]
    public void Is_AnFfmpegError_MatchesItsExitCodeOrItsText(int exitCode, string stderr, bool matches)
        => NoSpace.Is(new FfmpegException("ffmpeg", "-i in.mov out.mp4", exitCode, stderr)).Should().Be(matches);
}
