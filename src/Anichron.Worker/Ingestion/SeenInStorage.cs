using Anichron.Core.Domain;
using Anichron.Worker.Files;
using Anichron.Worker.Ingestion.Pipeline;
using NodaTime;
using System.IO.Abstractions;

namespace Anichron.Worker.Ingestion;

/// <summary>The one place a crawl marks a row as seen: when, and its own file's modified time.</summary>
/// <param name="clock">Says when.</param>
/// <param name="fileSystem">Reads the file's modified time.</param>
internal sealed class SeenInStorage(IClock clock, IFileSystem fileSystem)
{
    /// <summary>Puts the row at the file's path and stamps it as seen now, with that file's modified time.</summary>
    /// <param name="context">The item, whose storage config roots the path.</param>
    /// <param name="asset">The row.</param>
    /// <param name="relativePath">The file's path, relative to the storage config root.</param>
    public void Stamp(IngestionContext context, MediaAsset asset, string relativePath)
    {
        asset.FilePath = relativePath;
        asset.FileName = fileSystem.Path.GetFileName(relativePath);
        asset.LastSeenInStorage = clock.GetCurrentInstant();
        asset.FileModifiedAt = FileTimes.LastWriteTimeOf(
            fileSystem.FileInfo.New(fileSystem.Path.Combine(context.Config.RootPath, relativePath)));
    }
}
