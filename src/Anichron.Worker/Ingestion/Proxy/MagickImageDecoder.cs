using ImageMagick;
using ImageMagick.Formats;
using System.Text.RegularExpressions;

namespace Anichron.Worker.Ingestion.Proxy;

internal interface IUprightImageDecoder
{
    Task<UprightImage> DecodeAsync(byte[] original, IReadOnlyCollection<ProxyBound> bounds, CancellationToken ct);
}

internal delegate void CompletenessCheck(ReadOnlySpan<byte> original);

/// <summary>The pixels a format can make its decoder hold beyond the picture's own size.</summary>
/// <param name="original">The whole file.</param>
internal delegate ulong HiddenPixels(ReadOnlySpan<byte> original);

internal sealed partial class MagickImageDecoder : IUprightImageDecoder
{
    /// <summary>The most pixels a picture may declare; the largest files cameras write hold about 200 megapixels.</summary>
    internal const ulong PixelBudget = 250_000_000;

    private readonly record struct Kind(MagickFormat Format, CompletenessCheck? EnsureComplete, HiddenPixels? HiddenPixels = null, Func<byte[], byte[]>? FirstFrame = null);

    public Task<UprightImage> DecodeAsync(byte[] original, IReadOnlyCollection<ProxyBound> bounds, CancellationToken ct)
    {
        var kind = KindOf(original);
        kind.EnsureComplete?.Invoke(original);
        return Task.FromResult(Upright(Read(kind.FirstFrame?.Invoke(original) ?? original, kind, bounds)));
    }

    /// <summary>The picture made ready for its proxies; disposed when that fails.</summary>
    /// <param name="image">The picture as it was decoded.</param>
    internal static UprightImage Upright(MagickImage image)
    {
        try
        {
            Normalise(image);
            return new UprightImage(image);
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    private static void Normalise(MagickImage image)
    {
        image.AutoOrient();

        var profile = image.GetColorProfile();
        if (image.ColorSpace == ColorSpace.CMYK)
        {
            TransformToSrgb(image);
            profile = null;
        }

        image.Strip();
        if (profile is not null)
            SetProfileIfUsable(image, profile);

        image.BackgroundColor = MagickColors.White;
        image.Alpha(AlphaAction.Remove);
    }

    private static void TransformToSrgb(MagickImage image)
    {
        try
        {
            image.TransformColorSpace(ColorProfiles.USWebCoatedSWOP, ColorProfiles.SRGB);
        }
        catch (MagickErrorException ex) when (BlamesTheProfile(ex))
        {
            image.RemoveProfile("icc");
            image.TransformColorSpace(ColorProfiles.USWebCoatedSWOP, ColorProfiles.SRGB);
        }
    }

    private static void SetProfileIfUsable(MagickImage image, IColorProfile profile)
    {
        try
        {
            image.SetProfile(profile);
        }
        catch (MagickErrorException ex) when (BlamesTheProfile(ex))
        {
            image.RemoveProfile("icc");
        }
    }

    private static bool BlamesTheProfile(MagickErrorException error)
        => error.Message.StartsWith("ColorspaceColorProfileMismatch", StringComparison.Ordinal)
            || error.Message.StartsWith("UnableToCreateColorTransform", StringComparison.Ordinal);

    private static Kind KindOf(byte[] original) => original switch
    {
        [0xFF, 0xD8, ..] => new(MagickFormat.Jpeg, ImageCompleteness.EnsureJpeg),
        [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, ..] => new(MagickFormat.Png, ImageCompleteness.EnsurePng),
        [(byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'7' or (byte)'9', (byte)'a', ..] => new(MagickFormat.Gif, ImageCompleteness.EnsureGif),
        [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P', ..]
            => new(MagickFormat.WebP, ImageCompleteness.EnsureWebp, FirstFrame: WebpAnimation.FirstFrame),
        [(byte)'I', (byte)'I', 0x2A, 0x00, ..] or [(byte)'M', (byte)'M', 0x00, 0x2A, ..] => new(MagickFormat.Tiff, null, TiffDirectory.TilePixels),
        [(byte)'B', (byte)'M', ..] when !BmpHeader.HoldsAnotherPicture(original) => new(MagickFormat.Bmp, ImageCompleteness.EnsureBmp),
        _ when IsHeicStill(original) => new(MagickFormat.Heic, ImageCompleteness.EnsureHeif, HeifPixels),
        _ when IsAvifStill(original) => new(MagickFormat.Avif, ImageCompleteness.EnsureHeif, HeifPixels),
        _ => throw new UnreadableImageException("The file is not in an image format the Worker reads."),
    };

    private static ulong HeifPixels(ReadOnlySpan<byte> heif)
        => Math.Max(HeifCodedSize.LargestPixels(heif), HeifCanvasSize.LargestPixels(heif));

    private static bool IsHeicStill(byte[] original)
        => MajorBrand(original) is [(byte)'h', (byte)'e', (byte)'i', (byte)'c']
            or [(byte)'h', (byte)'e', (byte)'i', (byte)'x']
            or [(byte)'m', (byte)'i', (byte)'f', (byte)'1'];

    private static bool IsAvifStill(byte[] original) => MajorBrand(original) is [(byte)'a', (byte)'v', (byte)'i', (byte)'f'];

    private static ReadOnlySpan<byte> MajorBrand(byte[] original)
        => original is [_, _, _, _, (byte)'f', (byte)'t', (byte)'y', (byte)'p', _, _, _, _, ..] ? original.AsSpan(8, 4) : [];

    private static MagickImage Read(byte[] original, Kind kind, IReadOnlyCollection<ProxyBound> bounds)
    {
        try
        {
            var settings = new MagickReadSettings { Format = kind.Format };
            var hidden = kind.HiddenPixels?.Invoke(original) ?? 0;
            var header = new MagickImageInfo(original, settings);
            EnsureWithinBudget(Math.Max((ulong)header.Width * header.Height, hidden));
            if (kind.Format == MagickFormat.Jpeg && bounds.Count > 0)
                settings.SetDefines(new JpegReadDefines { Size = DecodeSize(header, bounds) });
            return new MagickImage(original, settings);
        }
        catch (MagickErrorException ex) when (BlamesTheFile(ex))
        {
            throw new UnreadableImageException(ex.Message, ex);
        }
    }

    /// <summary>
    /// Whether <paramref name="error"/> comes from the file, not from this machine.
    /// </summary>
    /// <param name="error">What Magick threw.</param>
    internal static bool BlamesTheFile(MagickErrorException error)
        => error is MagickCorruptImageErrorException
            || (error is MagickCoderErrorException && !OutOfMemory().IsMatch(error.Message))
            || (error is MagickImageErrorException && error.Message.StartsWith("NegativeOrZeroImageSize", StringComparison.Ordinal));

    [GeneratedRegex("^(?!.*(greater than filesize|out of memory reading of|frame requires too much memory)).*(memory|alloc|no space)", RegexOptions.IgnoreCase)]
    private static partial Regex OutOfMemory();

    private static void EnsureWithinBudget(ulong pixels)
    {
        if (pixels > PixelBudget)
            throw new UnreadableImageException($"The picture declares {pixels} pixels, more than the {PixelBudget} the Worker decodes.");
    }

    private static MagickGeometry DecodeSize(MagickImageInfo header, IReadOnlyCollection<ProxyBound> bounds)
    {
        var stored = new PixelSize((int)header.Width, (int)header.Height);
        var largest = bounds.Select(b => b.FitTo(stored)).MaxBy(t => (long)t.Width * t.Height);
        return new MagickGeometry((uint)largest.Width, (uint)largest.Height);
    }
}
