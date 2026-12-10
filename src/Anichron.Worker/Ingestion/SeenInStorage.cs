using Anichron.Core.Domain;
using Anichron.Worker.Ingestion.Pipeline;
using NodaTime;
using System.IO.Abstractions;

namespace Anichron.Worker.Ingestion;

/// <summary>The one place a crawl marks a row as seen: when, and its own file's modified time.</summary>
/// <param name="clock">Says when.</param>
/// <param name="fileSystem">Reads the file's modified time.</param>
internal sealed class SeenInStorage(IClock clock, IFileSystem fileSystem)
{
    /// <summary>Stamps the row as seen now, with the modified time of the file at its path.</summary>
    /// <param name="context">The item, whose storage config roots the row's path.</param>
    /// <param name="asset">A tracked row, at its new path already.</param>
    public void Stamp(IngestionContext context, MediaAsset asset)
    {
        asset.LastSeenInStorage = clock.GetCurrentInstant();
        asset.FileModifiedAt = FileTimes.LastWriteTimeOf(
            fileSystem.FileInfo.New(fileSystem.Path.Combine(context.Config.RootPath, asset.FilePath)));
    }
}
