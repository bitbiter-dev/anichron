using ImageMagick;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>A decoded picture, turned upright.</summary>
/// <param name="image">Its pixels.</param>
/// <param name="memory">The memory reserved for them, returned with them; a copy made after a shrink has none.</param>
internal sealed class UprightImage(MagickImage image, IDisposable? memory = null) : IDisposable
{
    internal MagickImage Pixels { get; } = image;

    public PixelSize Size => new((int)Pixels.Width, (int)Pixels.Height);

    public UprightImage Clone() => new((MagickImage)Pixels.Clone());

    public void ShrinkTo(PixelSize size)
        => Pixels.Resize(new MagickGeometry((uint)size.Width, (uint)size.Height) { IgnoreAspectRatio = true });

    public void Dispose()
    {
        Pixels.Dispose();
        memory?.Dispose();
    }
}
