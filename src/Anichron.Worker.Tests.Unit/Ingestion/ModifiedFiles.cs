using NodaTime;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion;

/// <summary>Files whose last write time has ticks below the microsecond, which a stored modified time drops.</summary>
internal static class ModifiedFiles
{
    public static DateTime Photo => new DateTime(2024, 3, 5, 6, 7, 8, DateTimeKind.Utc).AddTicks(1_234_567);

    public static Instant PhotoStored => Instant.FromUtc(2024, 3, 5, 6, 7, 8).PlusTicks(1_234_560);

    public static DateTime Video => new DateTime(2022, 10, 30, 21, 45, 0, DateTimeKind.Utc).AddTicks(9_876_543);

    public static Instant VideoStored => Instant.FromUtc(2022, 10, 30, 21, 45, 0).PlusTicks(9_876_540);

    public static void AddModified(this MockFileSystem fileSystem, string path, DateTime lastWriteUtc)
    {
        fileSystem.AddEmptyFile(path);
        fileSystem.File.SetLastWriteTimeUtc(path, lastWriteUtc);
    }
}
