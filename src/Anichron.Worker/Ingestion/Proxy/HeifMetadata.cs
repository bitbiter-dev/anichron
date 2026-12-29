namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Hides a HEIF's EXIF and XMP items from its decoder, which turns the picture by its own properties alone.</summary>
internal static class HeifMetadata
{
    /// <summary>The file as Magick gets it.</summary>
    /// <param name="heif">The whole file.</param>
    /// <exception cref="IncompleteImageException">A box ends after what holds it.</exception>
    /// <exception cref="UnreadableImageException">
    /// A box is smaller than its header, the list of items is cut short or longer than <see cref="HeifItemTable.ItemLimit"/>, or the file has a <c>mini</c> box, which the decoder reads instead of the <c>meta</c> box.
    /// </exception>
    public static BarePicture Strip(byte[] heif)
    {
        var types = MetadataTypes(heif);
        if (types.Count == 0)
            return new(heif);

        var file = (byte[])heif.Clone();
        foreach (var type in types)
            "skip"u8.CopyTo(file.AsSpan(type));
        return new(file);
    }

    private static List<int> MetadataTypes(ReadOnlySpan<byte> heif)
    {
        List<int> types = [];
        var boxes = heif;
        while (IsoBox.TryTake(ref boxes, out var box, out var meta))
        {
            if (box.SequenceEqual("mini"u8))
                throw new UnreadableImageException("The HEIF describes its picture in a mini box, which the Worker does not read.");
            if (!box.SequenceEqual("meta"u8))
                continue;

            var described = IsoBox.AfterVersion(meta);
            heif.Overlaps(described, out var start);
            types.AddRange(HeifItemTable.Read(described).Items
                .OfType<HeifItem>()
                .Where(item => item.Type is "Exif" or "mime")
                .Select(item => start + item.TypeAt));
        }

        return types;
    }
}
