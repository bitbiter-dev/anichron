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

/// <summary>The bytes of JPEG coefficients a format's decoder holds beside its pixels.</summary>
/// <param name="original">The whole file.</param>
internal delegate ulong HeldCoefficients(ReadOnlySpan<byte> original);

internal sealed partial class MagickImageDecoder(PictureMemory memory) : IUprightImageDecoder
{
    /// <summary>The most pixels a picture may declare; the largest files cameras write hold about 200 megapixels.</summary>
    internal const ulong PixelBudget = 250_000_000;

    private const int colourSpaceOffset = 16;

    /// <summary>How the Worker reads a format.</summary>
    /// <param name="Format">The coder.</param>
    /// <param name="BytesPerPixel">
    /// The most memory a decode and its first shrink took per pixel, beside the file and its <paramref name="LargestBlock"/>,
    /// measured in the Worker's image over the format's variants and rounded up.
    /// </param>
    /// <param name="EnsureComplete">Fails a cut file.</param>
    /// <param name="HiddenPixels">Pixels the header ping misses.</param>
    /// <param name="LargestBlock">What the decoder holds beside its pixels.</param>
    /// <param name="Strip">Takes out the metadata the decoder must not see.</param>
    /// <param name="HevcBytesPerPixel">What counts instead of <paramref name="BytesPerPixel"/> for a HEIF that is all HEVC.</param>
    /// <param name="Coefficients">The JPEG coefficients it holds, and the most memory per pixel a decode took beside them, measured the same way.</param>
    private readonly record struct Kind(
        MagickFormat Format,
        int BytesPerPixel,
        CompletenessCheck EnsureComplete,
        HiddenPixels? HiddenPixels = null,
        LargestBlock? LargestBlock = null,
        Func<byte[], BarePicture>? Strip = null,
        int? HevcBytesPerPixel = null,
        (HeldCoefficients Of, int BytesPerPixel)? Coefficients = null);

    public async Task<UprightImage> DecodeAsync(byte[] original, IReadOnlyCollection<ProxyBound> bounds, CancellationToken ct)
    {
        var kind = KindOf(original);
        kind.EnsureComplete(original);
        var picture = kind.Strip?.Invoke(original) ?? new BarePicture(original);
        var settings = new MagickReadSettings { Format = kind.Format };
        var hidden = kind.HiddenPixels?.Invoke(picture.File) ?? 0;
        var header = new MagickImageInfo();
        BlamingTheFile(() => header.Read(picture.File, settings));
        var pixels = Math.Max((ulong)header.Width * header.Height, hidden);
        EnsureWithinBudget(pixels);
        if (kind.Format == MagickFormat.Jpeg && bounds.Count > 0)
            settings.SetDefines(new JpegReadDefines { Size = DecodeSize(header, bounds) });

        var reservation = await memory.ReserveAsync(EstimatedBytes(original, picture.File, kind, pixels), ct);
        return Upright(new UprightImage(new MagickImage(), reservation), picture, settings);
    }

    /// <summary>The picture decoded and made ready for its proxies; disposed when that fails.</summary>
    /// <param name="image">What takes the pixels.</param>
    /// <param name="picture">The file, and what its metadata said of its look.</param>
    /// <param name="settings">How to read the file.</param>
    internal static UprightImage Upright(UprightImage image, BarePicture picture, MagickReadSettings settings)
    {
        try
        {
            BlamingTheFile(() => image.Pixels.Read(picture.File, settings));
            if (picture.Orientation is { } orientation)
                image.Pixels.Orientation = (Orientation)orientation;
            if (picture.ColourProfile is { } profile && image.Pixels.GetColorProfile() is null)
                ApplyProfile(() => image.Pixels.SetProfile(new ColorProfile(profile)));
            Normalise(image.Pixels);
            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    private static long EstimatedBytes(byte[] original, byte[] bare, Kind kind, ulong pixels)
    {
        var block = kind.LargestBlock?.Invoke(bare) ?? default;
        var files = ReferenceEquals(bare, original) ? original.Length : (long)original.Length + bare.Length;
        var perPixel = kind.HevcBytesPerPixel is { } hevc && HeifCodec.IsHevcAlone(original) ? hevc : kind.BytesPerPixel;
        var held = (long)Math.Max(pixels, block.Pixels);
        var withCoefficients = kind.Coefficients is { } coefficients ? (held * coefficients.BytesPerPixel) + (long)coefficients.Of(bare) : 0;
        return files + (long)block.Bytes + Math.Max(held * perPixel, withCoefficients);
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
        if (image.GetColorProfile() is { } profile && !IsForCmyk(profile.ToByteArray()))
            image.RemoveProfile("icc");
        ApplyProfile(
            () => image.TransformColorSpace(ColorProfiles.USWebCoatedSWOP, ColorProfiles.SRGB),
            () =>
            {
                image.RemoveProfile("icc");
                image.TransformColorSpace(ColorProfiles.USWebCoatedSWOP, ColorProfiles.SRGB);
            });
    }

    /// <summary>Whether an ICC profile's header names CMYK as its colour space; Magick.NET throws on a name it does not know.</summary>
    /// <param name="profile">The profile.</param>
    private static bool IsForCmyk(ReadOnlySpan<byte> profile)
        => profile[Math.Min(colourSpaceOffset, profile.Length)..].StartsWith("CMYK"u8);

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
        _ when JpegSegment.IsJpeg(original) => new(MagickFormat.Jpeg, 9, ImageCompleteness.EnsureJpeg, Strip: JpegMetadata.Strip, Coefficients: (jpeg => JpegScans.Of(jpeg).CoefficientBytes, 5)),
        [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, ..] => new(MagickFormat.Png, 12, ImageCompleteness.EnsurePng, Strip: PngMetadata.Strip),
        [(byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'7' or (byte)'9', (byte)'a', ..] => new(MagickFormat.Gif, 6, ImageCompleteness.EnsureGif, Strip: GifMetadata.Strip),
        [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P', ..]
            => new(MagickFormat.WebP, 9, ImageCompleteness.EnsureWebp, Strip: WebpMetadata.Strip),
        _ when TiffDirectory.IsTiff(original) => new(
            MagickFormat.Tiff, 13, ImageCompleteness.EnsureTiff, TiffPixels, TiffDirectory.LargestBlock, TiffMetadata.Strip,
            Coefficients: (tiff => TiffWork.Of(tiff).CoefficientBytes, 13)),
        [(byte)'B', (byte)'M', ..] when !BmpHeader.HoldsAnotherPicture(original) => new(MagickFormat.Bmp, 9, ImageCompleteness.EnsureBmp),
        _ when IsHeicStill(original) => Heif(MagickFormat.Heic),
        _ when IsAvifStill(original) => Heif(MagickFormat.Avif),
        _ => throw new UnreadableImageException("The file is not in an image format the Worker reads."),
    };

    private static Kind Heif(MagickFormat format)
        => new(format, 26, ImageCompleteness.EnsureHeif, HeifPixels, Strip: HeifMetadata.Strip, HevcBytesPerPixel: 13);

    private static ulong TiffPixels(ReadOnlySpan<byte> tiff)
        => Math.Max(TiffDirectory.TilePixels(tiff), TiffWork.Of(tiff).LargestFrame);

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
