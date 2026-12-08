using Anichron.Worker.Ingestion.Proxy;
using ImageMagick;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class UprightImageTests
{
    private static UprightImage Blank(uint width, uint height) => new(new MagickImage(MagickColors.Black, width, height));

    [Fact]
    public void Size_IsTheImagesWidthAndHeight()
    {
        using var image = Blank(30, 20);

        image.Size.Should().Be(new PixelSize(30, 20));
    }

    [Fact]
    public void ShrinkTo_TargetOfAnotherAspect_LandsOnExactlyThatSize()
    {
        using var image = Blank(100, 100);

        image.ShrinkTo(new PixelSize(10, 50));

        image.Size.Should().Be(new PixelSize(10, 50));
    }

    [Fact]
    public void Clone_ShrunkCopy_LeavesTheOriginalItsSize()
    {
        using var image = Blank(40, 20);

        using var copy = image.Clone();
        copy.ShrinkTo(new PixelSize(4, 2));

        image.Size.Should().Be(new PixelSize(40, 20));
        copy.Size.Should().Be(new PixelSize(4, 2));
    }

    [Fact]
    public void Dispose_ReleasesTheWrappedImage()
    {
        var pixels = new MagickImage(MagickColors.Black, 2, 2);

        new UprightImage(pixels).Dispose();

        pixels.Invoking(p => p.Clone()).Should().Throw<ObjectDisposedException>();
    }
}
