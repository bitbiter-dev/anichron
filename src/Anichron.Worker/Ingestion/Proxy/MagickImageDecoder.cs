using ImageMagick;

namespace Anichron.Worker.Ingestion.Proxy;

internal delegate void CompletenessCheck(ReadOnlySpan<byte> original);

internal sealed class MagickImageDecoder : IUprightImageDecoder2
{
    private readonly record struct Kind(MagickFormat Format, CompletenessCheck? EnsureComplete);

    public Task<UprightImage> DecodeAsync(byte[] original, CancellationToken ct)
    {
        var kind = KindOf(original);
        kind.EnsureComplete?.Invoke(original);
        var image = Read(original, kind.Format);
        try
        {
            Normalise(image, kind.Format);
        }
        catch
        {
            image.Dispose();
            throw;
        }

        return Task.FromResult(new UprightImage(image));
    }

    private static void Normalise(MagickImage image, MagickFormat format)
    {
        if (format != MagickFormat.Heic)
            image.AutoOrient();

        var profile = image.GetColorProfile();
        if (image.ColorSpace == ColorSpace.CMYK)
        {
            image.TransformColorSpace(ColorProfiles.USWebCoatedSWOP, ColorProfiles.SRGB);
            profile = null;
        }

        image.Strip();
        if (profile is not null)
            image.SetProfile(profile);

        image.BackgroundColor = MagickColors.White;
        image.Alpha(AlphaAction.Remove);
    }

    private static Kind KindOf(byte[] original) => original switch
    {
        [0xFF, 0xD8, ..] => new(MagickFormat.Jpeg, ImageCompleteness.EnsureJpeg),
        [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, ..] => new(MagickFormat.Png, ImageCompleteness.EnsurePng),
        [(byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'7' or (byte)'9', (byte)'a', ..] => new(MagickFormat.Gif, ImageCompleteness.EnsureGif),
        [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P', ..]
            => new(MagickFormat.WebP, ImageCompleteness.EnsureWebp),
        [(byte)'I', (byte)'I', 0x2A, 0x00, ..] or [(byte)'M', (byte)'M', 0x00, 0x2A, ..] => new(MagickFormat.Tiff, null),
        [(byte)'B', (byte)'M', ..] => new(MagickFormat.Bmp, ImageCompleteness.EnsureBmp),
        _ when IsHeifStill(original) => new(MagickFormat.Heic, ImageCompleteness.EnsureHeif),
        _ => throw new UnreadableImageException("The file is not a JPEG, PNG, GIF, WebP, TIFF, BMP or HEIF still image."),
    };

    private static bool IsHeifStill(byte[] original)
        => original is [_, _, _, _, (byte)'f', (byte)'t', (byte)'y', (byte)'p', .. var brand]
           && brand is [(byte)'h', (byte)'e', (byte)'i', (byte)'c', ..]
               or [(byte)'h', (byte)'e', (byte)'i', (byte)'x', ..]
               or [(byte)'m', (byte)'i', (byte)'f', (byte)'1', ..];

    private static MagickImage Read(byte[] original, MagickFormat format)
    {
        try
        {
            return new MagickImage(original, format);
        }
        catch (MagickCorruptImageErrorException ex)
        {
            throw new UnreadableImageException(ex.Message, ex);
        }
    }
}

internal interface IUprightImageDecoder2
{
    Task<UprightImage> DecodeAsync(byte[] original, CancellationToken ct);
}
