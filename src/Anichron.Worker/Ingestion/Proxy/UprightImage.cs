using ImageMagick;

namespace Anichron.Worker.Ingestion.Proxy;

internal readonly record struct PixelSize(int Width, int Height);

internal sealed class UprightImage(MagickImage image) : IDisposable
{
    internal MagickImage Pixels { get; } = image;

    public PixelSize Size => new((int)Pixels.Width, (int)Pixels.Height);

    public UprightImage Clone() => new((MagickImage)Pixels.Clone());

    public void ShrinkTo(PixelSize size)
        => Pixels.Resize(new MagickGeometry((uint)size.Width, (uint)size.Height) { IgnoreAspectRatio = true });

    public void Dispose() => Pixels.Dispose();
}
