using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using ImageMagick;
using Microsoft.Extensions.Options;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class MagickImageProcessorTests
{
    private static readonly WorkerSettings Settings = new()
    {
        ThumbnailJpegQuality = 60,
        PreviewJpegQuality = 90,
    };

    private static MagickImageProcessor Processor() => new(Options.Create(Settings));

    private static UprightImage Blank(uint width, uint height) => new(new MagickImage(MagickColors.Gray, width, height));

    // A 32x16 gradient: red grows with x, green with y, blue falls with both.
    private static UprightImage Gradient()
    {
        var rgb = new byte[32 * 16 * 3];
        for (var y = 0; y < 16; y++)
        {
            for (var x = 0; x < 32; x++)
            {
                var i = ((y * 32) + x) * 3;
                (rgb[i], rgb[i + 1], rgb[i + 2]) = ((byte)(x * 8), (byte)(y * 16), (byte)(255 - (x * 4) - (y * 4)));
            }
        }

        return new(new MagickImage(rgb, new PixelReadSettings(32, 16, StorageType.Char, PixelMapping.RGB)));
    }

    [Fact]
    public async Task EncodeThumbnailAsync_EncodesAJpegAtTheGivenSizeAndConfiguredQualityAsync()
    {
        using var source = Blank(120, 60);

        using var thumbnail = new MagickImage(await Processor().EncodeThumbnailAsync(source, TestContext.Current.CancellationToken));

        thumbnail.Format.Should().Be(MagickFormat.Jpeg);
        (thumbnail.Width, thumbnail.Height).Should().Be((120u, 60u));
        thumbnail.Quality.Should().Be(60);
    }

    [Fact]
    public async Task EncodeFullPreviewAsync_EncodesAJpegAtTheGivenSizeAndConfiguredQualityAsync()
    {
        using var source = Blank(160, 100);

        using var preview = new MagickImage(await Processor().EncodeFullPreviewAsync(source, TestContext.Current.CancellationToken));

        preview.Format.Should().Be(MagickFormat.Jpeg);
        (preview.Width, preview.Height).Should().Be((160u, 100u));
        preview.Quality.Should().Be(90);
    }

    [Fact]
    public async Task ComputeBlurhashAsync_Gradient_MatchesTheReferenceEncodingAsync()
    {
        using var source = Gradient();

        var hash = await Processor().ComputeBlurhashAsync(source, TestContext.Current.CancellationToken);

        hash.Should().Be("LxH2Ts2yw#XAqVWGjuaigMfkfQfk", "Blurhash.ImageSharp encoded the same pixels at 4x3 components");
    }
}
