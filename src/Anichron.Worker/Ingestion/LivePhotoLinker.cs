using Anichron.Core.Domain;
using System.IO.Abstractions;

namespace Anichron.Worker.Ingestion;

internal sealed record LivePhotoLinkResult(
    IReadOnlyList<IngestionItem> Items,
    IReadOnlySet<string> ClaimedPaths);

internal interface ILivePhotoLinker
{
    LivePhotoLinkResult Link(IEnumerable<string> filesInDirectory, string rootPath);
}

internal sealed class LivePhotoLinker(IFileSystem fileSystem) : ILivePhotoLinker
{
    public LivePhotoLinkResult Link(IEnumerable<string> filesInDirectory, string rootPath)
    {
        var files = filesInDirectory.ToLookup(path => MediaFormats.Of(path)?.LivePhoto);
        var photoFiles = files[LivePhotoRole.Photo].ToList();
        var videosByBaseName = files[LivePhotoRole.Video].ToLookup(BaseNameOf, StringComparer.OrdinalIgnoreCase);

        var items = new List<IngestionItem>(photoFiles.Count);
        var claimedPaths = new HashSet<string>(StringComparer.Ordinal);

        foreach (var photoPath in photoFiles)
        {
            claimedPaths.Add(photoPath);
            var photoRelativePath = fileSystem.Path.GetRelativePath(rootPath, photoPath);

            if (VideoOf(photoPath, videosByBaseName) is { } videoPath)
            {
                var videoRelativePath = fileSystem.Path.GetRelativePath(rootPath, videoPath);
                items.Add(new LivePhotoPairItem(photoPath, photoRelativePath, videoPath, videoRelativePath));
                claimedPaths.Add(videoPath);
            }
            else
            {
                items.Add(new SingleFileItem(photoPath, photoRelativePath, MediaType.Image));
            }
        }

        return new LivePhotoLinkResult(items, claimedPaths);
    }

    /// <summary>The video of a photo: of several whose names differ only in case, one spelled as the photo before the
    /// others, then the first in ordinal order.</summary>
    /// <param name="photoPath">The photo.</param>
    /// <param name="videosByBaseName">The folder's videos.</param>
    private string? VideoOf(string photoPath, ILookup<string, string> videosByBaseName)
        => videosByBaseName[BaseNameOf(photoPath)]
            .OrderByDescending(videoPath => BaseNameOf(videoPath) == BaseNameOf(photoPath))
            .ThenBy(videoPath => videoPath, StringComparer.Ordinal)
            .FirstOrDefault();

    private string BaseNameOf(string path) => fileSystem.Path.GetFileNameWithoutExtension(path);
}
