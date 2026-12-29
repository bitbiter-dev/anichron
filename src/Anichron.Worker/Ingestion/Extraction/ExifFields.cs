using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Exif.Makernotes;
using MetadataExtractor.Formats.Tiff;
using MetadataExtractor.IO;
using Directory = MetadataExtractor.Directory;

namespace Anichron.Worker.Ingestion.Extraction;

/// <summary>Reads only the EXIF fields the Worker uses, each once.</summary>
/// <param name="withPhotoshop">Whether to read the Photoshop blocks an entry holds.</param>
internal sealed class ExifFields(bool withPhotoshop) : ExifTiffHandler([], exifStartOffset: 0)
{
    private readonly HashSet<(Type Directory, int Tag)> seen = [];

    private readonly PictureDirectories embedded = new();

    /// <summary>Reads a TIFF up to where it is broken.</summary>
    /// <param name="tiff">The TIFF.</param>
    /// <param name="fields">Takes its fields.</param>
    public static void ReadUpToBreak(IndexedReader tiff, ITiffHandler fields)
    {
        try
        {
            TiffReader.ProcessTiff(tiff, fields);
        }
        catch (Exception ex) when (ex is ImageProcessingException or IOException or OverflowException)
        {
            // What was read before the break counts.
        }
    }

    /// <summary>The directories read so far, before those of the metadata an entry holds.</summary>
    public IReadOnlyList<Directory> ToList() => [.. Directories, .. embedded.ToList()];

    private bool IsFirst(int tag) => seen.Add((CurrentDirectory!.GetType(), tag));

    public override bool HasFollowerIfd() => false;

    public override bool TryEnterSubIfd(int tagId)
        => tagId is ExifIfd0Directory.TagExifSubIfdOffset or ExifIfd0Directory.TagGpsInfoOffset && IsFirst(tagId) && base.TryEnterSubIfd(tagId);

    /// <inheritdoc/>
    /// <returns>Whether the entry is done with: false only for a field to read.</returns>
    public override bool CustomProcessTag(in TiffReaderContext context, int tagId, int valueOffset, int byteCount)
    {
        if (!IsFirst(tagId))
            return true;
        if (IsField(CurrentDirectory, tagId))
            return false;

        if (tagId == ExifDirectoryBase.TagMakernote && CurrentDirectory is ExifSubIfdDirectory && IsApples(context, valueOffset, byteCount))
            return base.CustomProcessTag(context, tagId, valueOffset, byteCount);

        if (tagId == ExifDirectoryBase.TagApplicationNotes)
            embedded.AddXmp(context.Reader.GetBytes(valueOffset, byteCount));
        else if (tagId == ExifDirectoryBase.TagIptcNaa)
            embedded.AddIptc(context.Reader.GetBytes(valueOffset, byteCount));
        else if (tagId == ExifDirectoryBase.TagPhotoshopSettings && withPhotoshop)
            embedded.AddPhotoshop(context.Reader.GetBytes(valueOffset, byteCount));
        return true;
    }

    /// <summary>Whether the Worker uses a field.</summary>
    /// <param name="directory">The directory it is in.</param>
    /// <param name="tag">The field's tag.</param>
    public static bool IsField(Directory? directory, int tag) => directory switch
    {
        ExifIfd0Directory => tag is ExifDirectoryBase.TagMake or ExifDirectoryBase.TagModel or ExifDirectoryBase.TagOrientation
            or ExifDirectoryBase.TagImageWidth or ExifDirectoryBase.TagImageHeight,
        ExifSubIfdDirectory => tag is ExifDirectoryBase.TagDateTimeOriginal or ExifDirectoryBase.TagTimeZoneOriginal or ExifDirectoryBase.TagLensModel,
        GpsDirectory => tag is GpsDirectory.TagLatitude or GpsDirectory.TagLatitudeRef or GpsDirectory.TagLongitude or GpsDirectory.TagLongitudeRef,
        AppleMakernoteDirectory => tag is AppleMakernoteDirectory.TagBurstUuid,
        _ => false,
    };

    private static bool IsApples(in TiffReaderContext context, int valueOffset, int byteCount)
    {
        var header = "Apple iOS\0"u8;
        return header.SequenceEqual(context.Reader.GetBytes(valueOffset, Math.Min(byteCount, header.Length)));
    }
}
