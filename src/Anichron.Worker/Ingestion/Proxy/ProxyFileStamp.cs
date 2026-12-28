using Anichron.Worker.Files;
using NodaTime;
using System.IO.Abstractions;

namespace Anichron.Worker.Ingestion.Proxy;

internal readonly record struct ProxyFileStamp(long SizeBytes, Instant LastWriteTime)
{
    /// <summary>The file's size and last write time, as <see cref="FileTimes.LastWriteTimeOf(IFileInfo)"/> keeps it.</summary>
    /// <param name="file">The file as it is now.</param>
    public static ProxyFileStamp Of(IFileInfo file) => new(file.Length, FileTimes.LastWriteTimeOf(file));
}
