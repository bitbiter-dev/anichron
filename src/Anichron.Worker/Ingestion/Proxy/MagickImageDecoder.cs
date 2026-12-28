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

    private readonly record struct Kind(MagickFormat Format, CompletenessCheck EnsureComplete, HiddenPixels? HiddenPixels = null, Func<byte[], BarePicture>? Strip = null);

    public Task<UprightImage> DecodeAsync(byte[] original, IReadOnlyCollection<ProxyBound> bounds, CancellationToken ct)
    {
        var kind = KindOf(original);
        kind.EnsureComplete(original);
        var picture = kind.Strip?.Invoke(original) ?? new BarePicture(original);
        return Task.FromResult(Upright(Read(picture.File, kind, bounds), picture));
    }

    /// <summary>The picture made ready for its proxies; disposed when that fails.</summary>
    /// <param name="image">The picture as it was decoded.</param>
    /// <param name="picture">What its metadata said of its look.</param>
    internal static UprightImage Upright(MagickImage image, BarePicture picture = default)
    {
        try
        {
            if (picture.Orientation is { } orientation)
                image.Orientation = (Orientation)orientation;
            if (picture.ColourProfile is { } profile && image.GetColorProfile() is null)
                ApplyProfile(() => image.SetProfile(new ColorProfile(profile)));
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
            ApplyProfile(() => image.SetProfile(profile));

        image.BackgroundColor = MagickColors.White;
        image.Alpha(AlphaAction.Remove);
    }

    private static void TransformToSrgb(MagickImage image)
    {
        if (image.GetColorProfile() is { ColorSpace: not ColorSpace.CMYK })
            image.RemoveProfile("icc");
        ApplyProfile(
            () => image.TransformColorSpace(ColorProfiles.USWebCoatedSWOP, ColorProfiles.SRGB),
            () =>
            {
                image.RemoveProfile("icc");
                image.TransformColorSpace(ColorProfiles.USWebCoatedSWOP, ColorProfiles.SRGB);
            });
    }

    private static void ApplyProfile(Action apply, Action? whenRefused = null)
    {
        try
        {
            apply();
        }
        catch (MagickErrorException ex) when (BlamesTheProfile(ex))
        {
            whenRefused?.Invoke();
        }
    }

    internal static bool BlamesTheProfile(MagickErrorException error)
        => error.Message.StartsWith("ColorspaceColorProfileMismatch", StringComparison.Ordinal)
            || error.Message.StartsWith("UnableToCreateColorTransform", StringComparison.Ordinal);

    private static Kind KindOf(byte[] original) => original switch
    {
        [0xFF, 0xD8, ..] => new(MagickFormat.Jpeg, ImageCompleteness.EnsureJpeg, Strip: JpegMetadata.Strip),
        [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, ..] => new(MagickFormat.Png, ImageCompleteness.EnsurePng, Strip: PngMetadata.Strip),
        [(byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'7' or (byte)'9', (byte)'a', ..] => new(MagickFormat.Gif, ImageCompleteness.EnsureGif, Strip: GifMetadata.Strip),
        [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P', ..]
            => new(MagickFormat.WebP, ImageCompleteness.EnsureWebp, Strip: WebpMetadata.Strip),
        _ when TiffDirectory.IsTiff(original) => new(MagickFormat.Tiff, ImageCompleteness.EnsureTiff, TiffDirectory.TilePixels, TiffMetadata.Strip),
        [(byte)'B', (byte)'M', ..] when !BmpHeader.HoldsAnotherPicture(original) => new(MagickFormat.Bmp, ImageCompleteness.EnsureBmp),
        _ when IsHeicStill(original) => new(MagickFormat.Heic, ImageCompleteness.EnsureHeif, HeifPixels, HeifMetadata.Strip),
        _ when IsAvifStill(original) => new(MagickFormat.Avif, ImageCompleteness.EnsureHeif, HeifPixels, HeifMetadata.Strip),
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
