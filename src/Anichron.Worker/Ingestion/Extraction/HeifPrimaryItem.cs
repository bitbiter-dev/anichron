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

    /// <summary>The coded image's size (<c>ispe</c>); null when the file gives none.</summary>
    public HeifSize? CodedSize { get; init; }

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

    /// <summary>Reads the primary item's transforms and size; none when the file has no primary item or it has none.</summary>
    /// <param name="stream">The file, positioned at its start.</param>
    public static HeifPrimaryItem Read(Stream stream)
    {
        uint? primary = null;
        var properties = new List<IHeifProperty?>();
        var start = stream.Position;
        HeifAtoms.ProcessMeta(stream, meta =>
        {
            if (meta.TypeString == "pitm")
                primary = ItemId(meta.Reader, HeifAtoms.FullBoxHeader(meta.Reader).Version);
            Into(meta, "iprp", iprp => Into(iprp, "ipco", property => properties.Add(Property(property))));
        });
        if (primary is not { } item)
            return None;

        List<int> indexes = [];
        stream.Position = start;
        HeifAtoms.ProcessMeta(stream, meta => Into(meta, "iprp", iprp =>
        {
            if (iprp.TypeString != "ipma")
                return;
            foreach (var (_, itsIndexes) in Associations(iprp.Reader).Where(association => association.Item == item))
                indexes = itsIndexes;
        }));
        var its = indexes.Where(index => index >= 1 && index <= properties.Count).Select(index => properties[index - 1]).ToList();
        return new([.. its.OfType<IHeifTransform>()]) { CodedSize = its.OfType<HeifSize>().LastOrDefault() };
    }

    private static void Into(AtomCallbackArgs atom, string type, Action<AtomCallbackArgs> children)
    {
        if (atom.TypeString == type)
            QuickTimeReader.ProcessAtoms(atom.Stream, children, atom.BytesLeft);
    }

    private static IHeifProperty? Property(AtomCallbackArgs property) => property.TypeString switch
    {
        "irot" => new HeifOrientation(ExifOrientation.OfDisplayRotation((property.Reader.GetByte() & 3) * 90)),
        "imir" => new HeifOrientation((property.Reader.GetByte() & 1) == 0 ? ExifOrientation.FlipTopBottom : ExifOrientation.FlipLeftRight),
        "clap" => CleanAperture(property.Reader),
        "ispe" => Size(property.Reader),
        _ => null,
    };

    private static HeifSize Size(SequentialReader reader)
    {
        HeifAtoms.FullBoxHeader(reader);
        return new(reader.GetUInt32(), reader.GetUInt32());
    }

    private static HeifCleanAperture? CleanAperture(SequentialReader reader)
    {
        var width = HeifFraction.Parse(reader.GetUInt32(), reader.GetUInt32());
        var height = HeifFraction.Parse(reader.GetUInt32(), reader.GetUInt32());
        var horizontalOffset = HeifFraction.Parse(reader.GetInt32(), reader.GetUInt32());
        var verticalOffset = HeifFraction.Parse(reader.GetInt32(), reader.GetUInt32());
        return width is { } w && height is { } h && horizontalOffset is { } x && verticalOffset is { } y ? new(w, h, x, y) : null;
    }

    private static IEnumerable<(uint Item, List<int> Indexes)> Associations(SequentialReader reader)
    {
        var (version, flags) = HeifAtoms.FullBoxHeader(reader);
        var entries = reader.GetUInt32();
        for (var entry = 0u; entry < entries; entry++)
        {
            var item = ItemId(reader, version);
            var count = reader.GetByte();
            var indexes = new List<int>();
            for (var association = 0; association < count; association++)
                indexes.Add((flags & 1) == 0 ? reader.GetByte() & 0x7F : reader.GetUInt16() & 0x7FFF);
            yield return (item, indexes);
        }
    }

    private static uint ItemId(SequentialReader reader, int version) => version == 0 ? reader.GetUInt16() : reader.GetUInt32();
}
