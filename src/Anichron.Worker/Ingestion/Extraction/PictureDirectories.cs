using Anichron.Worker.Ingestion.Proxy;
using MetadataExtractor;
using MetadataExtractor.Formats.Iptc;
using MetadataExtractor.Formats.Tiff;
using MetadataExtractor.Formats.Xmp;
using MetadataExtractor.IO;
using System.Buffers.Binary;
using System.Text;
using XmpCore;
using Directory = MetadataExtractor.Directory;

namespace Anichron.Worker.Ingestion.Extraction;

/// <summary>
/// The directories read from a picture so far, the first of each kind. Each block of metadata adds the fields the Worker uses,
/// in time proportional to its length.
/// </summary>
internal sealed class PictureDirectories
{
    private const byte iptcMarker = 0x1C;
    private const int iptcHeader = 5;
    private const int longIptcLength = 0x8000;

    private readonly Dictionary<Type, Directory> directories = [];

    public IReadOnlyList<Directory> ToList() => [.. directories.Values];

    public void Add(IEnumerable<Directory> read)
    {
        foreach (var directory in read)
            directories.TryAdd(directory.GetType(), directory);
    }

    /// <summary>Adds a TIFF's fields.</summary>
    /// <param name="tiff">The file.</param>
    public void AddTiff(IndexedReader tiff)
    {
        var fields = new ExifFields(withPhotoshop: true);
        TiffReader.ProcessTiff(tiff, fields);
        Add(fields.ToList());
    }

    /// <summary>Adds an EXIF block's fields, up to where it is broken.</summary>
    /// <param name="exif">The block, with or without its <c>Exif</c> header.</param>
    /// <param name="withPhotoshop">Whether to read the Photoshop blocks in it; false for a block that is in one itself.</param>
    public void AddExif(byte[] exif, bool withPhotoshop = true)
    {
        var fields = new ExifFields(withPhotoshop);
        var start = exif.AsSpan().StartsWith(EmbeddedOrientation.ExifHeader) ? EmbeddedOrientation.ExifHeader.Length : 0;
        try
        {
            TiffReader.ProcessTiff(new ByteArrayReader(exif, start), fields);
        }
        catch (Exception ex) when (ex is ImageProcessingException or IOException or OverflowException)
        {
            // What was read before the break counts.
        }

        Add(fields.ToList());
    }

    /// <summary>Adds the date an XMP packet has.</summary>
    /// <param name="xmp">The packet.</param>
    public void AddXmp(ReadOnlySpan<byte> xmp)
    {
        if (XmpPacket.Property(xmp, XmpConstants.NsPhotoshop, RecordedDates.XmpDateProperty) is not { } date)
            return;

        var meta = XmpMetaFactory.Create();
        meta.SetProperty(XmpConstants.NsPhotoshop, RecordedDates.XmpDateProperty, date);
        var directory = new XmpDirectory();
        directory.SetXmpMeta(meta);
        Add([directory]);
    }

    /// <summary>Adds the first date an IPTC block has, with its first time, up to a value too long for a plain length.</summary>
    /// <param name="iptc">The block.</param>
    public void AddIptc(ReadOnlySpan<byte> iptc)
    {
        var directory = new IptcDirectory();
        while (TryTakeIptc(ref iptc, out var tag, out var value))
        {
            if (tag is IptcDirectory.TagDateCreated or IptcDirectory.TagTimeCreated && !directory.ContainsTag(tag))
                directory.Set(tag, Encoding.UTF8.GetString(value));
        }

        if (directory.ContainsTag(IptcDirectory.TagDateCreated))
            Add([directory]);
    }

    /// <summary>Adds what a picture's Photoshop resource blocks hold.</summary>
    /// <param name="blocks">The blocks.</param>
    public void AddPhotoshop(ReadOnlySpan<byte> blocks)
    {
        while (PhotoshopResources.TryTake(ref blocks, out var id, out var data))
        {
            if (id == PhotoshopResources.IptcId)
                AddIptc(data);
            else if (id == PhotoshopResources.ExifId)
                AddExif(data.ToArray(), withPhotoshop: false);
            else if (id == PhotoshopResources.XmpId)
                AddXmp(data);
        }
    }

    private static bool TryTakeIptc(ref ReadOnlySpan<byte> iptc, out int tag, out ReadOnlySpan<byte> value)
    {
        tag = 0;
        value = default;
        if (iptc.Length < iptcHeader || iptc[0] != iptcMarker)
            return false;

        tag = BinaryPrimitives.ReadUInt16BigEndian(iptc[1..]);
        var length = BinaryPrimitives.ReadUInt16BigEndian(iptc[3..]);
        if (length >= longIptcLength || length > iptc.Length - iptcHeader)
            return false;

        value = iptc.Slice(iptcHeader, length);
        iptc = iptc[(iptcHeader + length)..];
        return true;
    }
}
