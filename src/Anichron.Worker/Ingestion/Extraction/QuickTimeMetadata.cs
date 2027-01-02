using MetadataExtractor;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.QuickTime;
using MetadataExtractor.Formats.Tiff;
using MetadataExtractor.IO;
using System.Text;
using Directory = MetadataExtractor.Directory;

namespace Anichron.Worker.Ingestion.Extraction;

/// <summary>
/// Reads the fields of a QuickTime or MP4 video that the Worker uses, and no others, in time proportional to the file's
/// length. An atom too short for its fields reads as zeros.
/// </summary>
internal sealed class QuickTimeMetadata
{
    private const int movieHeaderLength = 32;
    private const int trackHeaderLength = 96;
    private const int trackTimesLength = 20;
    private const int longTrackTimesLength = 32;
    private const int trackLayerLength = 16;
    private const int handlerLength = 12;
    private const int handlerTypeOffset = 8;
    private const int keysHeaderLength = 8;
    private const int dataHeaderLength = 8;
    private const int locationHeaderLength = 4;
    private const int versionLength = 4;
    private const int flagsLength = 3;
    private const ulong latestPlausibleCreation = 1UL << 37;
    private const uint utf8Text = 1;
    private const int longestText = 1024;
    private const int largestCanonBlock = 1 << 20;

    private readonly Dictionary<Type, Directory> directories = [];
    private readonly QuickTimeMetadataHeaderDirectory items = new();
    private bool hasParsedKeyedDate;

    private static ReadOnlySpan<byte> CanonId => [0x85, 0xC0, 0xB6, 0x87, 0x82, 0x0F, 0x11, 0xE0, 0x81, 0x11, 0xF4, 0xCE, 0x46, 0x2B, 0x6A, 0x48];

    /// <summary>The directories of a video: the first of each kind, and of its tracks the first with a size.</summary>
    /// <param name="stream">The file, positioned at its start.</param>
    public static IReadOnlyList<Directory> Read(Stream stream)
    {
        var video = new QuickTimeMetadata();
        QuickTimeReader.ProcessAtoms(stream, video.ReadFile);
        return [video.items, .. video.directories.Values];
    }

    private void ReadFile(AtomCallbackArgs atom)
    {
        if (atom.TypeString == "moov")
            ReadChildren(atom, ReadMovie);
    }

    private void ReadMovie(AtomCallbackArgs atom)
    {
        Action<AtomCallbackArgs>? read = atom.TypeString switch
        {
            "mvhd" => ReadMovieHeader,
            "trak" => track => ReadChildren(track, ReadTrack),
            "meta" => metadata => ReadMetadata(metadata, isItemList: false),
            "udta" => userData => ReadChildren(userData, ReadUserData),
            "uuid" => ReadCanonBox,
            _ => null,
        };
        read?.Invoke(atom);
    }

    private void ReadCanonBox(AtomCallbackArgs atom)
    {
        if (FirstBytes(atom, CanonId.Length).AsSpan().SequenceEqual(CanonId))
            ReadChildren(atom, ReadCanonBlock);
    }

    private void ReadMovieHeader(AtomCallbackArgs atom)
    {
        var header = Header(atom, movieHeaderLength);
        var hasLongTimes = HasLongTimes(header);
        var created = TimeIn(header, hasLongTimes);
        TimeIn(header, hasLongTimes);
        var unitsPerSecond = header.GetUInt32();
        var length = TimeIn(header, hasLongTimes);
        var directory = new QuickTimeMovieHeaderDirectory();
        if (created <= latestPlausibleCreation)
            directory.Set(QuickTimeMovieHeaderDirectory.TagCreated, RecordedDates.QuickTimeEpoch.AddSeconds(created));
        if (length != (hasLongTimes ? ulong.MaxValue : uint.MaxValue))
            Durations.Set(directory, QuickTimeMovieHeaderDirectory.TagDuration, (double)length / unitsPerSecond);
        directories.TryAdd(typeof(QuickTimeMovieHeaderDirectory), directory);
    }

    /// <summary>Reads a header's version, which says whether its times take 64 bits.</summary>
    /// <param name="header">The header, at its start.</param>
    private static bool HasLongTimes(SequentialByteArrayReader header)
    {
        var version = header.GetByte();
        header.Skip(flagsLength);
        return version == 1;
    }

    private static ulong TimeIn(SequentialByteArrayReader header, bool isLong) => isLong ? header.GetUInt64() : header.GetUInt32();

    private void ReadTrack(AtomCallbackArgs atom)
    {
        if (atom.TypeString != "tkhd")
            return;

        var header = Header(atom, trackHeaderLength);
        header.Skip(HasLongTimes(header) ? longTrackTimesLength : trackTimesLength);
        header.Skip(trackLayerLength);
        var matrix = header.GetMatrix();
        var track = new QuickTimeTrackHeaderDirectory();
        track.Set(QuickTimeTrackHeaderDirectory.TagWidth, header.Get32BitFixedPoint());
        track.Set(QuickTimeTrackHeaderDirectory.TagHeight, header.Get32BitFixedPoint());
        track.Set(QuickTimeTrackHeaderDirectory.TagRotation, RotationOf(matrix));
        if (Frames.HasSize(track))
            directories.TryAdd(typeof(QuickTimeTrackHeaderDirectory), track);
    }

    private static double RotationOf(float[] matrix)
        => (180 / Math.PI * Math.Atan2(matrix[0] + matrix[3], matrix[1] + matrix[4])) - 45;

    private void ReadUserData(AtomCallbackArgs atom)
    {
        if (atom.TypeString == "meta")
        {
            ReadMetadata(atom, isItemList: true);
        }
        else if (atom.TypeString == "\u00a9xyz")
        {
            var length = Header(atom, locationHeaderLength).GetUInt16();
            items.Set(QuickTimeMetadataHeaderDirectory.TagGpsLocation, new StringValue(FirstBytes(atom, length), Encoding.UTF8));
        }
    }

    /// <summary>Reads metadata items, which name their fields themselves in an item list, and by a key's number otherwise.</summary>
    /// <param name="atom">The atom that holds them.</param>
    /// <param name="isItemList">Which of the two they are when no handler says so.</param>
    private void ReadMetadata(AtomCallbackArgs atom, bool isItemList)
    {
        List<int?> keys = [];
        var hasVersion = atom.Reader.GetUInt32() == 0;
        atom.Stream.Position -= versionLength;
        ReadChildren(atom, ReadPart, hasVersion ? versionLength : 0);

        void ReadPart(AtomCallbackArgs part)
        {
            Action<AtomCallbackArgs>? read = part.TypeString switch
            {
                "hdlr" => ReadHandler,
                "keys" => list => ReadChildren(list, key => keys.Add(TagNamed(TextOf(key)?.ToString())), keysHeaderLength),
                "ilst" => list => ReadChildren(list, ReadListed),
                _ => null,
            };
            read?.Invoke(part);
        }

        void ReadHandler(AtomCallbackArgs handler)
        {
            var header = Header(handler, handlerLength);
            header.Skip(handlerTypeOffset);
            var type = header.Get4ccString();
            isItemList = type == "mdir" || (isItemList && type != "mdta");
        }

        void ReadListed(AtomCallbackArgs item)
        {
            if (TagOf(item) is { } tag)
                ReadChildren(item, data => ReadValue(data, tag, isKeyed: !isItemList));
        }

        int? TagOf(AtomCallbackArgs item)
            => isItemList ? TagNamed(item.TypeString.TrimStart('\u00a9', '@')) : keys.ElementAtOrDefault((int)item.Type - 1);
    }

    private static int? TagNamed(string? name)
        => name is not null && QuickTimeMetadataHeaderDirectory.TryGetTag(name, out var tag)
           && tag is QuickTimeMetadataHeaderDirectory.TagCreationDate or QuickTimeMetadataHeaderDirectory.TagGpsLocation
            ? tag
            : null;

    private void ReadValue(AtomCallbackArgs data, int tag, bool isKeyed)
    {
        if (data.TypeString != "data" || Header(data, dataHeaderLength).GetUInt32() != utf8Text || TextOf(data) is not { } text)
            return;

        if (tag == QuickTimeMetadataHeaderDirectory.TagCreationDate)
            SetDate(text, isKeyed);
        else
            items.Set(tag, text);
    }

    /// <summary>Takes a date in place of the one before it only when it parses, and never an item list's in place of a keyed one that does.</summary>
    /// <param name="text">The date.</param>
    /// <param name="isKeyed">Whether a key names it.</param>
    private void SetDate(StringValue text, bool isKeyed)
    {
        var date = new QuickTimeMetadataHeaderDirectory();
        date.Set(QuickTimeMetadataHeaderDirectory.TagCreationDate, text);
        var parses = RecordedDates.AppleClockTime(date) is not null;
        if (items.ContainsTag(QuickTimeMetadataHeaderDirectory.TagCreationDate) && (!parses || (hasParsedKeyedDate && !isKeyed)))
            return;

        hasParsedKeyedDate = parses && isKeyed;
        items.Set(QuickTimeMetadataHeaderDirectory.TagCreationDate, text);
    }

    private void ReadCanonBlock(AtomCallbackArgs atom)
    {
        Directory? directory = atom.TypeString switch
        {
            "CMT1" => new ExifIfd0Directory(),
            "CMT2" => new ExifSubIfdDirectory(),
            "CMT4" => new GpsDirectory(),
            _ => null,
        };
        if (directory is not null && directories.TryAdd(directory.GetType(), directory))
            ExifFields.ReadUpToBreak(new ByteArrayReader(FirstBytes(atom, largestCanonBlock)), new CanonFields(directory));
    }

    private static void ReadChildren(AtomCallbackArgs atom, Action<AtomCallbackArgs> read, int after = 0)
    {
        atom.Reader.Skip(Math.Min(after, atom.BytesLeft));
        atom.ProcessChildren(read, _ => { });
    }

    private static byte[] FirstBytes(AtomCallbackArgs atom, int length) => atom.Reader.GetBytes((int)Math.Min(length, atom.BytesLeft));

    private static SequentialByteArrayReader Header(AtomCallbackArgs atom, int length)
    {
        var header = new byte[length];
        FirstBytes(atom, length).CopyTo(header, 0);
        return new(header);
    }

    private static StringValue? TextOf(AtomCallbackArgs atom)
        => atom.BytesLeft > longestText ? null : new StringValue(FirstBytes(atom, longestText), Encoding.UTF8);

    /// <summary>Reads one directory's fields, each once, and nothing it points at.</summary>
    /// <param name="directory">Takes the fields.</param>
    private sealed class CanonFields(Directory directory) : ExifTiffHandler([], exifStartOffset: 0)
    {
        private readonly HashSet<int> seen = [];

        public override TiffStandard ProcessTiffMarker(ushort marker)
        {
            PushDirectory(directory);
            return TiffStandard.Tiff;
        }

        public override bool HasFollowerIfd() => false;

        public override bool TryEnterSubIfd(int tagId) => false;

        public override bool CustomProcessTag(in TiffReaderContext context, int tagId, int valueOffset, int byteCount)
            => !seen.Add(tagId) || !ExifFields.IsField(directory, tagId);
    }
}
