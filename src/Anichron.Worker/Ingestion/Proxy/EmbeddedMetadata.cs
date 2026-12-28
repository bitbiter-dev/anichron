namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>The metadata a picture's file holds. EXIF wins over XMP, and what the format holds itself over a Photoshop block.</summary>
internal readonly ref struct EmbeddedMetadata
{
    /// <summary>An EXIF block, or a whole TIFF, whose own directory holds the same tags.</summary>
    public ReadOnlySpan<byte> Exif { get; init; }

    public ReadOnlySpan<byte> Xmp { get; init; }

    public ReadOnlySpan<byte> Photoshop { get; init; }

    /// <summary>The picture whose file is <paramref name="file"/>, with what this metadata says of its look.</summary>
    /// <param name="file">The file without the metadata.</param>
    public BarePicture Of(byte[] file)
    {
        var photoshop = new PhotoshopResources(Photoshop);
        var orientation = EmbeddedOrientation.OfExif(Exif) ?? EmbeddedOrientation.OfExif(photoshop.Exif)
            ?? EmbeddedOrientation.OfXmp(Xmp) ?? EmbeddedOrientation.OfXmp(photoshop.Xmp);
        return new(file, orientation, photoshop.ColourProfile.IsEmpty ? null : photoshop.ColourProfile.ToArray());
    }
}
