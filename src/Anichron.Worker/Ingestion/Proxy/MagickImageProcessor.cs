using Anichron.Worker.Settings;
using ImageMagick;
using Microsoft.Extensions.Options;

namespace Anichron.Worker.Ingestion.Proxy;

internal interface IImageProcessor2
{
    Task<byte[]> EncodeThumbnailAsync(UprightImage image, CancellationToken ct);
    Task<byte[]> EncodeFullPreviewAsync(UprightImage image, CancellationToken ct);
    Task<string> ComputeBlurhashAsync(UprightImage image, CancellationToken ct);
}

internal sealed class MagickImageProcessor(IOptions<WorkerSettings> options) : IImageProcessor2
{
    private readonly WorkerSettings settings = options.Value;

    public Task<byte[]> EncodeThumbnailAsync(UprightImage image, CancellationToken ct)
        => Task.FromResult(EncodeJpeg(image, settings.ThumbnailJpegQuality));

    public Task<byte[]> EncodeFullPreviewAsync(UprightImage image, CancellationToken ct)
        => Task.FromResult(EncodeJpeg(image, settings.PreviewJpegQuality));

    public Task<string> ComputeBlurhashAsync(UprightImage image, CancellationToken ct)
    {
        var (width, height) = image.Size;
        using var source = image.Pixels.GetPixelsUnsafe();
        var rgb = source.ToByteArray(PixelMapping.RGB)!;
        var pixels = new Blurhash.Pixel[width, height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = ((y * width) + x) * 3;
                pixels[x, y] = new Blurhash.Pixel(Blurhash.MathUtils.SRgbToLinear(rgb[i]), Blurhash.MathUtils.SRgbToLinear(rgb[i + 1]), Blurhash.MathUtils.SRgbToLinear(rgb[i + 2]));
            }
        }

        return Task.FromResult(Blurhash.Core.Encode(pixels, 4, 3));
    }

    private static byte[] EncodeJpeg(UprightImage image, int quality)
    {
        image.Pixels.Quality = (uint)quality;
        return image.Pixels.ToByteArray(MagickFormat.Jpeg);
    }
}
