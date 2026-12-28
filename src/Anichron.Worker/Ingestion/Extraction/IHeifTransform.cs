namespace Anichron.Worker.Ingestion.Extraction;

/// <summary>A property a HEIF gives an item.</summary>
internal interface IHeifProperty;

/// <summary>A transform libheif applies to a HEIF's primary item when it decodes it.</summary>
internal interface IHeifTransform : IHeifProperty;

/// <summary>An <c>irot</c> or <c>imir</c>.</summary>
/// <param name="Orientation">The transform as an EXIF orientation.</param>
internal sealed record HeifOrientation(int Orientation) : IHeifTransform;

/// <summary>A <c>clap</c>: the clean aperture the decoder crops the image to, as libheif's <c>Box_clap::get_crop</c> and its clamp compute it.</summary>
/// <param name="Width">The aperture's width.</param>
/// <param name="Height">The aperture's height.</param>
/// <param name="HorizontalOffset">The aperture centre's offset from the image centre, rightwards.</param>
/// <param name="VerticalOffset">The aperture centre's offset from the image centre, downwards.</param>
internal sealed record HeifCleanAperture(
    HeifFraction Width, HeifFraction Height, HeifFraction HorizontalOffset, HeifFraction VerticalOffset) : IHeifTransform
{
    /// <summary>The size libheif crops an image of the given size to, or null when the crop is empty.</summary>
    /// <param name="width">The image's width before the crop.</param>
    /// <param name="height">The image's height before the crop.</param>
    public (int Width, int Height)? Crop(int width, int height)
        => Extent(Width, HorizontalOffset, width, roundFirstDown: true) is { } croppedWidth
           && Extent(Height, VerticalOffset, height, roundFirstDown: false) is { } croppedHeight
            ? (croppedWidth, croppedHeight)
            : null;

    private static int? Extent(HeifFraction aperture, HeifFraction offset, int size, bool roundFirstDown)
    {
        var start = offset.Add(HeifFraction.Parse(size - 1, 2)!.Value).Subtract(aperture.Subtract(1).Divide(2));
        var first = roundFirstDown ? start.RoundDown() : start.Round();
        var last = aperture.Subtract(1).Add(first).Round();
        first = Math.Max(first, 0);
        if (last < 0 || last >= size)
            last = size - 1;
        return first <= last ? (int)(last - first + 1) : null;
    }
}
