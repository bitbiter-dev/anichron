using Anichron.Core.Domain;

namespace Anichron.Worker.Ingestion;

internal enum LivePhotoRole
{
    None = 0,
    Photo = 1,
    Video = 2,
}

/// <summary>A file format the crawl accepts.</summary>
/// <param name="Name">The format's name, one per format whatever its extensions.</param>
/// <param name="Type">Whether its files are photos or videos.</param>
/// <param name="Extensions">Its extensions, lower case and with the dot.</param>
/// <param name="LivePhoto">The part its files can play in a Live Photo pair.</param>
/// <param name="Demuxer">The FFmpeg demuxer that reads a video of this format; null for photos.</param>
internal sealed record MediaFormat(
    string Name, MediaType Type, IReadOnlyList<string> Extensions, LivePhotoRole LivePhoto, string? Demuxer = null);

/// <summary>Every format the crawl accepts, known by the file's extension.</summary>
internal static class MediaFormats
{
    public static IReadOnlyList<MediaFormat> All
        => [
            new("JPEG", MediaType.Image, [".jpg", ".jpeg"], LivePhotoRole.None),
            new("PNG", MediaType.Image, [".png"], LivePhotoRole.None),
            new("HEIC", MediaType.Image, [".heic"], LivePhotoRole.Photo),
            new("HEIF", MediaType.Image, [".heif"], LivePhotoRole.Photo),
            new("AVIF", MediaType.Image, [".avif"], LivePhotoRole.None),
            new("GIF", MediaType.Image, [".gif"], LivePhotoRole.None),
            new("WebP", MediaType.Image, [".webp"], LivePhotoRole.None),
            new("TIFF", MediaType.Image, [".tiff", ".tif"], LivePhotoRole.None),
            new("BMP", MediaType.Image, [".bmp"], LivePhotoRole.None),
            new("QuickTime", MediaType.Video, [".mov"], LivePhotoRole.Video, "mov"),
            new("MP4", MediaType.Video, [".mp4", ".m4v"], LivePhotoRole.None, "mov"),
            new("AVI", MediaType.Video, [".avi"], LivePhotoRole.None, "avi"),
        ];

    /// <summary>The format the path's extension names, or null when the crawl doesn't accept it.</summary>
    /// <param name="path">A file's path or name.</param>
    public static MediaFormat? Of(string path)
    {
        var extension = Path.GetExtension(path);
        return All.FirstOrDefault(format => format.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase));
    }
}
