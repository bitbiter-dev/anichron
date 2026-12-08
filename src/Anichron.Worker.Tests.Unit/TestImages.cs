using Anichron.Worker.Ingestion.Proxy;
using ImageMagick;
using MetadataExtractor;
using MetadataExtractor.Formats.Exif;

namespace Anichron.Worker.Tests.Unit;

public enum Corner { TopLeft = 0, TopRight = 1, BottomRight = 2, BottomLeft = 3 }

internal static class TestImages
{
    public static UprightImage Blank(int width, int height) => new(new MagickImage(MagickColors.Black, (uint)width, (uint)height));

    /// <summary>A black image whose top-left quarter is red.</summary>
    /// <param name="width">Its width.</param>
    /// <param name="height">Its height.</param>
    public static MagickImage Marked(uint width, uint height)
    {
        var image = new MagickImage(MagickColors.Black, width, height);
        using var mark = new MagickImage(MagickColors.Red, width / 2, height / 2);
        image.Composite(mark, 0, 0, CompositeOperator.Over);
        return image;
    }

    public static byte[] MarkedJpegWithOrientation(ushort orientation, uint width, uint height)
    {
        using var image = Marked(width, height);
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Orientation, orientation);
        image.SetProfile(exif);
        image.Orientation = (Orientation)orientation;
        var jpeg = image.ToByteArray(MagickFormat.Jpeg);
        ImageMetadataReader.ReadMetadata(new MemoryStream(jpeg))
            .OfType<ExifIfd0Directory>().Single()
            .GetUInt16(ExifDirectoryBase.TagOrientation).Should().Be(orientation);
        return jpeg;
    }

    public static Corner MarkedCorner(IMagickImage<byte> image)
    {
        var (left, right) = ((int)image.Width / 4, (int)image.Width * 3 / 4);
        var (top, bottom) = ((int)image.Height / 4, (int)image.Height * 3 / 4);
        (Corner Corner, int X, int Y)[] centres =
        [
            (Corner.TopLeft, left, top),
            (Corner.TopRight, right, top),
            (Corner.BottomRight, right, bottom),
            (Corner.BottomLeft, left, bottom),
        ];
        return centres.Single(c => ColourAt(image, c.X, c.Y).R > 128).Corner;
    }

    public static IMagickColor<byte> ColourAt(IMagickImage<byte> image, int x, int y)
    {
        using var pixels = image.GetPixels();
        return pixels.GetPixel(x, y).ToColor()!;
    }
}
