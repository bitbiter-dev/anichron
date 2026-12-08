using Anichron.Core.Domain;
using MetadataExtractor.Formats.QuickTime;
using MetadataExtractor.IO;

namespace Anichron.Worker.Ingestion.Extraction;

/// <summary>
/// A HEIF's primary item: its transforms (<c>irot</c>, <c>imir</c>, <c>clap</c>) in the order its <c>ipma</c> entry
/// lists them, the order libheif applies them in.
/// </summary>
/// <param name="Transforms">The transforms, first applied first.</param>
internal sealed record HeifPrimaryItem(IReadOnlyList<IHeifTransform> Transforms)
{
    public static HeifPrimaryItem None => new([]);

    /// <summary>The orientation that shows the stored image as the decoder does.</summary>
    public int Orientation => ExifOrientation.Compose(Transforms.OfType<HeifOrientation>().Select(transform => transform.Orientation));

    /// <summary>The size the decoder outputs, as stored: before <see cref="Orientation"/> turns it.</summary>
    /// <param name="width">The coded image's width (<c>ispe</c>).</param>
    /// <param name="height">The coded image's height (<c>ispe</c>).</param>
    public (int Width, int Height) StoredSize(int width, int height)
    {
        foreach (var transform in Transforms)
        {
            if (transform is HeifOrientation { Orientation: var orientation } && ExifOrientation.SwapsAxes(orientation))
                (width, height) = (height, width);
            else if (transform is HeifCleanAperture aperture)
                (width, height) = aperture.Crop(width, height) ?? (width, height);
        }

        return ExifOrientation.SwapsAxes(Orientation) ? (height, width) : (width, height);
    }

    /// <summary>Reads the primary item's transforms; none when the file has no primary item or it has none.</summary>
    /// <param name="stream">The file, positioned at its start.</param>
    public static HeifPrimaryItem Read(Stream stream)
    {
        uint? primary = null;
        var properties = new List<IHeifTransform?>();
        var associations = new Dictionary<uint, List<int>>();
        QuickTimeReader.ProcessAtoms(stream, top =>
        {
            if (top.TypeString != "meta")
                return;
            top.Reader.Skip(4);
            QuickTimeReader.ProcessAtoms(stream, meta =>
            {
                if (meta.TypeString == "pitm")
                    primary = ItemId(meta.Reader, FullBoxHeader(meta.Reader).Version);
                Into(meta, "iprp", iprp =>
                {
                    Into(iprp, "ipco", property => properties.Add(Transform(property)));
                    if (iprp.TypeString == "ipma")
                        ReadAssociations(iprp.Reader, associations);
                });
            }, top.BytesLeft);
        });

        return primary is { } item && associations.TryGetValue(item, out var indexes)
            ? new([.. indexes.Where(index => index >= 1 && index <= properties.Count).Select(index => properties[index - 1]).OfType<IHeifTransform>()])
            : None;
    }

    private static void Into(AtomCallbackArgs atom, string type, Action<AtomCallbackArgs> children)
    {
        if (atom.TypeString == type)
            QuickTimeReader.ProcessAtoms(atom.Stream, children, atom.BytesLeft);
    }

    private static IHeifTransform? Transform(AtomCallbackArgs property) => property.TypeString switch
    {
        "irot" => new HeifOrientation(ExifOrientation.OfDisplayRotation((property.Reader.GetByte() & 3) * 90)),
        "imir" => new HeifOrientation((property.Reader.GetByte() & 1) == 0 ? ExifOrientation.FlipTopBottom : ExifOrientation.FlipLeftRight),
        "clap" => CleanAperture(property.Reader),
        _ => null,
    };

    private static HeifCleanAperture? CleanAperture(SequentialReader reader)
    {
        var width = HeifFraction.Parse(reader.GetUInt32(), reader.GetUInt32());
        var height = HeifFraction.Parse(reader.GetUInt32(), reader.GetUInt32());
        var horizontalOffset = HeifFraction.Parse(reader.GetInt32(), reader.GetUInt32());
        var verticalOffset = HeifFraction.Parse(reader.GetInt32(), reader.GetUInt32());
        return width is { } w && height is { } h && horizontalOffset is { } x && verticalOffset is { } y ? new(w, h, x, y) : null;
    }

    private static void ReadAssociations(SequentialReader reader, Dictionary<uint, List<int>> associations)
    {
        var (version, flags) = FullBoxHeader(reader);
        var entries = reader.GetUInt32();
        for (var entry = 0u; entry < entries; entry++)
        {
            var item = ItemId(reader, version);
            var count = reader.GetByte();
            var indexes = new List<int>();
            for (var association = 0; association < count; association++)
                indexes.Add((flags & 1) == 0 ? reader.GetByte() & 0x7F : reader.GetUInt16() & 0x7FFF);
            associations[item] = indexes;
        }
    }

    private static (int Version, int Flags) FullBoxHeader(SequentialReader reader)
    {
        var version = reader.GetByte();
        reader.Skip(2);
        return (version, reader.GetByte());
    }

    private static uint ItemId(SequentialReader reader, int version) => version == 0 ? reader.GetUInt16() : reader.GetUInt32();
}
