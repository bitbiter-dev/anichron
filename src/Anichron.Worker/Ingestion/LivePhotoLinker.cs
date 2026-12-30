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
        var videoOf = Pair(photoFiles, files[LivePhotoRole.Video]);

        var items = new List<IngestionItem>(photoFiles.Count);
        var claimedPaths = new HashSet<string>(StringComparer.Ordinal);

        foreach (var photoPath in photoFiles)
        {
            claimedPaths.Add(photoPath);
            var photoRelativePath = fileSystem.Path.GetRelativePath(rootPath, photoPath);

            if (videoOf.TryGetValue(photoPath, out var videoPath))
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

    /// <summary>The video of each photo that has one, a video going to one photo only: of names that differ only in case
    /// or format, a pair spelled alike before the others, then one whose extensions are in the same case, then the first in ordinal order.</summary>
    /// <param name="photoPaths">The folder's photos.</param>
    /// <param name="videoPaths">The folder's videos.</param>
    private Dictionary<string, string> Pair(IEnumerable<string> photoPaths, IEnumerable<string> videoPaths)
    {
        var pairs = photoPaths
            .Join(videoPaths, BaseNameOf, BaseNameOf, (photo, video) => (Photo: photo, Video: video), StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(pair => BaseNameOf(pair.Photo) == BaseNameOf(pair.Video))
            .ThenByDescending(pair => HasUpperCaseExtension(pair.Photo) == HasUpperCaseExtension(pair.Video))
            .ThenBy(pair => pair.Photo, StringComparer.Ordinal)
            .ThenBy(pair => pair.Video, StringComparer.Ordinal);
        var videoOf = new Dictionary<string, string>();
        var taken = new HashSet<string>();
        foreach (var (photo, video) in pairs)
        {
            if (!videoOf.ContainsKey(photo) && taken.Add(video))
                videoOf.Add(photo, video);
        }

        return videoOf;
    }

    private bool HasUpperCaseExtension(string path) => char.IsUpper(fileSystem.Path.GetExtension(path)[1]);

    private string BaseNameOf(string path) => fileSystem.Path.GetFileNameWithoutExtension(path);
}
