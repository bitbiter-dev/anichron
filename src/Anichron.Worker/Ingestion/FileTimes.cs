using NodaTime;
using System.IO.Abstractions;

namespace Anichron.Worker.Ingestion;

internal static class FileTimes
{
    /// <summary>The file's last write time, truncated to the microseconds PostgreSQL keeps.</summary>
    /// <param name="file">The file as it is now.</param>
    public static Instant LastWriteTimeOf(IFileInfo file)
    {
        var ticks = Instant.FromDateTimeUtc(DateTime.SpecifyKind(file.LastWriteTimeUtc, DateTimeKind.Utc)).ToUnixTimeTicks();
        return Instant.FromUnixTimeTicks(ticks - (ticks % TimeSpan.TicksPerMicrosecond));
    }
}
