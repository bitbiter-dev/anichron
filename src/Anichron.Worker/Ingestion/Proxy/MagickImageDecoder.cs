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

/// <summary>The part of a picture a format's decoder holds whole at the file's own sample size.</summary>
/// <param name="original">The whole file.</param>
internal delegate HeldBlock LargestBlock(ReadOnlySpan<byte> original);

internal sealed partial class MagickImageDecoder(PictureMemory memory) : IUprightImageDecoder
{
    /// <summary>The most pixels a picture may declare; the largest files cameras write hold about 200 megapixels.</summary>
    internal const ulong PixelBudget = 250_000_000;

    /// <summary>How the Worker reads a format.</summary>
    /// <param name="Format">The coder.</param>
    /// <param name="BytesPerPixel">
    /// The most memory a decode and its first shrink took per pixel, beside the file and its <paramref name="LargestBlock"/>,
    /// measured in the Worker's image over the format's variants and rounded up.
    /// </param>
    /// <param name="EnsureComplete">Fails a cut file.</param>
    /// <param name="HiddenPixels">Pixels the header ping misses.</param>
    /// <param name="LargestBlock">What the decoder holds beside its pixels.</param>
    /// <param name="Cut">Drops what the decoder must not see.</param>
    private readonly record struct Kind(
        MagickFormat Format,
        int BytesPerPixel,
        CompletenessCheck EnsureComplete,
        HiddenPixels? HiddenPixels = null,
        LargestBlock? LargestBlock = null,
        Func<byte[], byte[]>? Cut = null);

    public async Task<UprightImage> DecodeAsync(byte[] original, IReadOnlyCollection<ProxyBound> bounds, CancellationToken ct)
    {
        var kind = KindOf(original);
        kind.EnsureComplete(original);
        var visible = kind.Cut?.Invoke(original) ?? original;
        var settings = new MagickReadSettings { Format = kind.Format };
        var hidden = kind.HiddenPixels?.Invoke(visible) ?? 0;
        var header = new MagickImageInfo();
        BlamingTheFile(() => header.Read(visible, settings));
        var pixels = Math.Max((ulong)header.Width * header.Height, hidden);
        EnsureWithinBudget(pixels);
        if (kind.Format == MagickFormat.Jpeg && bounds.Count > 0)
            settings.SetDefines(new JpegReadDefines { Size = DecodeSize(header, bounds) });

        var reservation = await memory.ReserveAsync(EstimatedBytes(original, visible, kind, pixels), ct);
        var image = new UprightImage(new MagickImage(), reservation);
        try
        {
            BlamingTheFile(() => image.Pixels.Read(visible, settings));
            Normalise(image.Pixels);
            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    private static long EstimatedBytes(byte[] original, byte[] visible, Kind kind, ulong pixels)
    {
        var block = kind.LargestBlock?.Invoke(original) ?? default;
        var files = ReferenceEquals(visible, original) ? original.Length : (long)original.Length + visible.Length;
        return files + (long)block.Bytes + ((long)Math.Max(pixels, block.Pixels) * kind.BytesPerPixel);
    }

    private static void Normalise(MagickImage image)
    {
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
        [0xFF, 0xD8, ..] => new(MagickFormat.Jpeg, 9, ImageCompleteness.EnsureJpeg),
        [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, ..] => new(MagickFormat.Png, 12, ImageCompleteness.EnsurePng, Cut: PngText.Cut),
        [(byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'7' or (byte)'9', (byte)'a', ..] => new(MagickFormat.Gif, 6, ImageCompleteness.EnsureGif),
        [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P', ..]
            => new(MagickFormat.WebP, 9, ImageCompleteness.EnsureWebp, Cut: WebpAnimation.FirstFrame),
        [(byte)'I', (byte)'I', 0x2A, 0x00, ..] or [(byte)'M', (byte)'M', 0x00, 0x2A, ..] => new(MagickFormat.Tiff, 10, ImageCompleteness.EnsureTiff, TiffDirectory.TilePixels, TiffDirectory.LargestBlock),
        [(byte)'B', (byte)'M', ..] when !BmpHeader.HoldsAnotherPicture(original) => new(MagickFormat.Bmp, 9, ImageCompleteness.EnsureBmp),
        _ when IsHeicStill(original) => new(MagickFormat.Heic, 13, ImageCompleteness.EnsureHeif, HeifPixels),
        _ when IsAvifStill(original) => new(MagickFormat.Avif, 26, ImageCompleteness.EnsureHeif, HeifPixels),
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

    private static void BlamingTheFile(Action read)
    {
        try
        {
            read();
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
            || (error is MagickCoderErrorException && !OutOfMemory().IsMatch(error.Message));

    [GeneratedRegex("^(?!.*greater than filesize).*(memory|alloc|no space)", RegexOptions.IgnoreCase)]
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
