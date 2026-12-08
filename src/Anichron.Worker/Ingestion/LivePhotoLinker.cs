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
        var photoFiles = new List<string>();
        var videoFilesByBaseName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in filesInDirectory)
        {
            var role = MediaFormats.Of(path)?.LivePhoto;
            if (role == LivePhotoRole.Photo)
                photoFiles.Add(path);
            else if (role == LivePhotoRole.Video)
                videoFilesByBaseName[fileSystem.Path.GetFileNameWithoutExtension(path)] = path;
        }

        var items = new List<IngestionItem>(photoFiles.Count);
        var claimedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var photoPath in photoFiles)
        {
            claimedPaths.Add(photoPath);
            var baseName = fileSystem.Path.GetFileNameWithoutExtension(photoPath);
            var photoRelativePath = fileSystem.Path.GetRelativePath(rootPath, photoPath);

            if (videoFilesByBaseName.TryGetValue(baseName, out var videoPath))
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
}
