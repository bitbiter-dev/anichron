using NodaTime;
using System.IO.Abstractions;

namespace Anichron.Worker.Files;

internal static class FileTimes
{
    /// <summary>The file's last write time, truncated to the microseconds PostgreSQL keeps.</summary>
    /// <param name="file">The file as it is now.</param>
    public static Instant LastWriteTimeOf(IFileInfo file) => Truncated(file.LastWriteTimeUtc);

    /// <summary>The held file's last write time, truncated to the microseconds PostgreSQL keeps.</summary>
    /// <param name="file">The held file.</param>
    public static Instant LastWriteTimeOf(OriginalFile file) => Truncated(file.LastWriteTimeUtc);

    private static Instant Truncated(DateTime lastWriteTimeUtc)
    {
        var ticks = Instant.FromDateTimeUtc(DateTime.SpecifyKind(lastWriteTimeUtc, DateTimeKind.Utc)).ToUnixTimeTicks();
        return Instant.FromUnixTimeTicks(ticks - (ticks % TimeSpan.TicksPerMicrosecond));
    }
}
