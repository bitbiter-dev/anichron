namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Hides a HEIF's EXIF and XMP items from its decoder, which turns the picture by its own properties alone.</summary>
internal static class HeifMetadata
{
    private const int fullBoxHeader = 4;

    /// <summary>The file as Magick gets it.</summary>
    /// <param name="heif">The whole file.</param>
    /// <exception cref="IncompleteImageException">A box ends after what holds it.</exception>
    /// <exception cref="UnreadableImageException">
    /// A box is smaller than its header, or the file has a <c>mini</c> box, which the decoder reads instead of the <c>meta</c> box.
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

            var parts = IsoBox.AfterVersion(meta);
            while (IsoBox.TryTake(ref parts, out var part, out var list))
            {
                if (part.SequenceEqual("iinf"u8))
                    AddMetadataTypes(types, heif, list);
            }
        }

        return types;
    }

    private static void AddMetadataTypes(List<int> types, ReadOnlySpan<byte> heif, ReadOnlySpan<byte> list)
    {
        var entries = list[Math.Min(fullBoxHeader + (list is [0, ..] ? sizeof(ushort) : sizeof(uint)), list.Length)..];
        while (IsoBox.TryTake(ref entries, out _, out var entry))
        {
            var typeAt = entry is [3, ..] ? 10 : 8;
            var type = entry[Math.Min(typeAt, entry.Length)..];
            if ((type.StartsWith("Exif"u8) || type.StartsWith("mime"u8)) && heif.Overlaps(type, out var offset))
                types.Add(offset);
        }
    }
}
