using Anichron.Worker.Files;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Recognises a write that failed because the disk has no space left or the quota is reached.</summary>
internal static class NoSpace
{
    private const int ffmpegNoSpaceExitCode = 228;

    public static bool Is(Exception exception) => exception switch
    {
        IOException io => LinuxFileCodes.IsOutOfSpace(io.HResult),
        FfmpegException ffmpeg => ffmpeg.ExitCode == ffmpegNoSpaceExitCode
            || ffmpeg.Stderr.Contains("No space left on device", StringComparison.Ordinal)
            || ffmpeg.Stderr.Contains("Disk quota exceeded", StringComparison.Ordinal),
        _ => false,
    };
}
