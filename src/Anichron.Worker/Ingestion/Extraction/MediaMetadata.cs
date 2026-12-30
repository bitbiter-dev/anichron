using Anichron.Core.Domain;
using Anichron.Worker.Ingestion.Proxy;
using MetadataExtractor;
using MetadataExtractor.Formats.Avi;
using MetadataExtractor.Formats.Bmp;
using MetadataExtractor.Formats.Gif;
using MetadataExtractor.Formats.Heif;
using MetadataExtractor.Formats.Jpeg;
using MetadataExtractor.Formats.Png;
using MetadataExtractor.Formats.Riff;
using MetadataExtractor.Formats.WebP;
using MetadataExtractor.IO;
using MetadataExtractor.Util;
using System.Buffers.Binary;
using Directory = MetadataExtractor.Directory;

namespace Anichron.Worker.Ingestion.Extraction;

/// <summary>Reads the metadata the Worker uses from a file, part by part, as MetadataExtractor's directories.</summary>
internal static class MediaMetadata
{
    private const int gifHeaderLength = 13;
    private const int largestBmpHeaderLength = 138;
    private const int riffSizeOffset = 4;
    private const int riffHeaderLength = 8;
    private const int aviStreamHeaderLength = 36;
    private const int aviScaleOffset = 20;
    private const int aviRateOffset = 24;
    private const int aviFramesOffset = 32;

    /// <summary>The directories of a photo or video.</summary>
    /// <param name="stream">The file, positioned at its start.</param>
    /// <param name="mediaType">What the item is. Its bytes alone decide whether it is read as a picture.</param>
    /// <exception cref="UnreadableImageException">The file is in no format the Worker reads for the media type.</exception>
    public static IReadOnlyList<Directory> Read(Stream stream, MediaType mediaType)
    {
        var type = FileTypeDetector.DetectFileType(stream);
        if (type is FileType.QuickTime or FileType.Mp4 && mediaType == MediaType.Video)
            return QuickTimeMetadata.Read(stream);
        if (type == FileType.Avi && mediaType == MediaType.Video)
            return ReadAvi(stream);

        var picture = new PictureDirectories();
        ReaderOf(type)(stream, picture);
        return picture.ToList();
    }

    private static Action<Stream, PictureDirectories> ReaderOf(FileType type) => type switch
    {
        FileType.Jpeg => ReadJpeg,
        FileType.Png => ReadPng,
        FileType.Gif => ReadGif,
        FileType.WebP => ReadWebp,
        FileType.Bmp => ReadBmp,
        FileType.Tiff or FileType.Cr2 => (stream, picture) => picture.AddTiff(new IndexedSeekingReader(stream)),
        FileType.Heif or FileType.Avif => ReadHeif,
        _ => throw new UnreadableImageException("The file is in no format the Worker reads metadata from."),
    };

    private static List<Directory> ReadAvi(Stream stream)
    {
        List<Directory> directories = [];
        var length = new AviDirectory();
        new RiffReader().ProcessRiff(new AviReader(stream), new AviChunks(new AviRiffHandler(directories), length));
        return length.IsEmpty ? directories : [.. directories, length];
    }

    private static void ReadWebp(Stream stream, PictureDirectories picture)
        => new RiffReader().ProcessRiff(new HeldPartsReader(stream), new WebpChunks(picture));

    private static void ReadBmp(Stream stream, PictureDirectories picture)
        => picture.Add(new BmpReader().Extract(Start(stream, largestBmpHeaderLength)).OfType<BmpHeaderDirectory>());

    private static SequentialByteArrayReader Start(Stream stream, int length)
    {
        var start = new byte[length];
        return new(start[..stream.ReadAtLeast(start, length, throwOnEndOfStream: false)]);
    }

    private static void ReadJpeg(Stream stream, PictureDirectories picture)
    {
        IJpegSegmentMetadataReader frames = new JpegReader();
        var segments = JpegSegmentReader
            .ReadSegments(new SequentialStreamReader(stream), [.. frames.SegmentTypes, JpegSegmentType.App1, JpegSegmentType.AppD])
            .ToLookup(segment => segment.Type);
        picture.Add(frames.ReadJpegSegments(frames.SegmentTypes.SelectMany(type => segments[type])));
        foreach (var body in segments[JpegSegmentType.App1].Select(segment => segment.Bytes))
        {
            if (body.AsSpan().StartsWith(EmbeddedOrientation.ExifHeader))
                picture.AddExif(body);
            else if (body.AsSpan().StartsWith(JpegMetadata.XmpHeader))
                picture.AddXmp(body.AsSpan(JpegMetadata.XmpHeader.Length));
        }

        foreach (var body in segments[JpegSegmentType.AppD].Select(segment => segment.Bytes))
        {
            picture.AddIptc(body);
            if (body.AsSpan().StartsWith(JpegMetadata.PhotoshopHeader))
                picture.AddPhotoshop(body.AsSpan(JpegMetadata.PhotoshopHeader.Length));
        }
    }

    private static void ReadPng(Stream stream, PictureDirectories picture)
    {
        var texts = new Dictionary<string, Action<byte[]>>
        {
            ["XML:com.adobe.xmp"] = text => picture.AddXmp(text),
            [PngMetadata.RawProfile + "xmp"] = text => picture.AddXmp(PngMetadata.FromHex(text)),
            [PngMetadata.RawProfile + "iptc"] = text => AddIptcProfile(PngMetadata.FromHex(text)),
            [PngMetadata.RawProfile + "exif"] = AddExifProfile,
            [PngMetadata.RawProfile + "APP1"] = AddExifProfile,
        };
        var types = new[] { PngChunkType.IHDR, PngChunkType.eXIf, PngChunkType.iTXt, PngChunkType.zTXt };
        foreach (var chunk in new PngChunkReader().Extract(new HeldPartsReader(stream), types))
        {
            if (chunk.ChunkType == PngChunkType.IHDR)
                picture.Add([PngSize(new PngHeader(chunk.Bytes))]);
            else if (chunk.ChunkType == PngChunkType.eXIf)
                picture.AddExif(chunk.Bytes);
            else if (PngMetadata.KeywordOf(chunk.Bytes, [.. texts.Keys]) is { } keyword && texts.Remove(keyword, out var add))
                add(PngMetadata.TextOf(chunk.ChunkType == PngChunkType.iTXt ? "iTXt"u8 : "zTXt"u8, chunk.Bytes));
        }

        void AddExifProfile(byte[] text) => picture.AddExif(PngMetadata.FromHex(text));

        void AddIptcProfile(byte[] iptc)
        {
            picture.AddIptc(iptc);
            picture.AddPhotoshop(iptc);
        }
    }

    private static PngDirectory PngSize(PngHeader header)
    {
        var directory = new PngDirectory(PngChunkType.IHDR);
        directory.Set(PngDirectory.TagImageWidth, header.ImageWidth);
        directory.Set(PngDirectory.TagImageHeight, header.ImageHeight);
        return directory;
    }

    private static void ReadGif(Stream stream, PictureDirectories picture)
    {
        var gif = new byte[stream.Length];
        stream.ReadExactly(gif);
        var header = gif[..Math.Min(gifHeaderLength, gif.Length)];
        picture.Add(new GifReader().Extract(new SequentialByteArrayReader(header)).OfType<GifHeaderDirectory>());
        var dated = GifBlock.Extensions(gif).FirstOrDefault(extension =>
            GifBlock.IsOf(gif.AsSpan(extension), "XMP DataXMP"u8) && XmpPacket.Names(gif.AsSpan(extension), RecordedDates.XmpDateProperty));
        picture.AddXmp(gif.AsSpan(dated));
    }

    private static void ReadHeif(Stream stream, PictureDirectories picture)
    {
        if (HeifPrimaryItem.Read(stream).CodedSize is { } size)
            picture.Add([PrimarySize(size)]);

        stream.Position = 0;
        var items = HeifMetadataItems.Read(stream);
        if (items.First("Exif", stream) is { } exif)
            picture.AddExif(HeifMetadataItems.WithoutOffset(exif));
        if (items.First("mime", stream) is { } xmp)
            picture.AddXmp(xmp);
    }

    private static HeicImagePropertiesDirectory PrimarySize(HeifSize size)
    {
        var directory = new HeicImagePropertiesDirectory(Frames.HeicPrimaryItemProperties);
        directory.Set(HeicImagePropertiesDirectory.TagImageWidth, size.Width);
        directory.Set(HeicImagePropertiesDirectory.TagImageHeight, size.Height);
        return directory;
    }

    /// <summary>Reads a file from front to back, and refuses a part that would end after the file before it takes memory for it.</summary>
    /// <param name="stream">The file.</param>
    /// <param name="isMotorolaByteOrder">The byte order.</param>
    private class HeldPartsReader(Stream stream, bool isMotorolaByteOrder = true) : SequentialStreamReader(stream, isMotorolaByteOrder)
    {
        private readonly Stream file = stream;

        public override SequentialReader WithByteOrder(bool isMotorolaByteOrder) => new HeldPartsReader(file, isMotorolaByteOrder);

        public override byte[] GetBytes(int count)
        {
            EnsureHeld(count);
            return base.GetBytes(count);
        }

        public override void GetBytes(Span<byte> bytes)
        {
            EnsureHeld(bytes.Length);
            base.GetBytes(bytes);
        }

        public override void Skip(long n)
        {
            EnsureHeld(n);
            base.Skip(n);
        }

        private void EnsureHeld(long count)
        {
            if (IsCloserToEnd(count))
                throw new ImageProcessingException($"A part of {count} bytes ends after the file.");
        }
    }

    /// <summary>Limits the size an AVI declares to what the file holds, and takes that for one left at zero: the library reads a
    /// size as a signed number, and no chunk after one that is not above zero.</summary>
    /// <param name="stream">The file.</param>
    /// <param name="isMotorolaByteOrder">The byte order.</param>
    private sealed class AviReader(Stream stream, bool isMotorolaByteOrder = true) : HeldPartsReader(stream, isMotorolaByteOrder)
    {
        private readonly Stream file = stream;

        public override SequentialReader WithByteOrder(bool isMotorolaByteOrder) => new AviReader(file, isMotorolaByteOrder);

        public override void GetBytes(Span<byte> bytes)
        {
            var isSize = Position == riffSizeOffset;
            base.GetBytes(bytes);
            if (!isSize)
                return;

            var held = Math.Min(file.Length - riffHeaderLength, int.MaxValue);
            var declared = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
            BinaryPrimitives.WriteInt32LittleEndian(bytes, (int)(declared == 0 ? held : Math.Min(declared, held)));
        }
    }

    /// <summary>Passes on an AVI's chunks except its stream headers, whose length the library's reader gets wrong from an
    /// hour on.</summary>
    /// <param name="avi">Reads the other chunks.</param>
    /// <param name="length">Takes the video's length.</param>
    private sealed class AviChunks(AviRiffHandler avi, AviDirectory length) : IRiffHandler
    {
        public bool ShouldAcceptRiffIdentifier(ReadOnlySpan<byte> identifier) => avi.ShouldAcceptRiffIdentifier(identifier);

        public bool ShouldAcceptChunk(string fourCc) => avi.ShouldAcceptChunk(fourCc);

        public bool ShouldAcceptList(ReadOnlySpan<byte> fourCc) => avi.ShouldAcceptList(fourCc);

        public void ProcessChunk(string fourCc, byte[] payload)
        {
            if (fourCc != "strh")
                avi.ProcessChunk(fourCc, payload);
            else if (payload.Length >= aviStreamHeaderLength && payload.AsSpan().StartsWith("vids"u8))
                Durations.Set(length, AviDirectory.TagDuration, SecondsOf(payload));
        }

        private static double SecondsOf(ReadOnlySpan<byte> streamHeader)
        {
            double unitsPerFrame = BinaryPrimitives.ReadUInt32LittleEndian(streamHeader[aviScaleOffset..]);
            var unitsPerSecond = BinaryPrimitives.ReadUInt32LittleEndian(streamHeader[aviRateOffset..]);
            return BinaryPrimitives.ReadUInt32LittleEndian(streamHeader[aviFramesOffset..]) * unitsPerFrame / unitsPerSecond;
        }

        public void AddError(string errorMessage)
        {
        }
    }

    private sealed class WebpChunks(PictureDirectories picture) : IRiffHandler
    {
        public bool ShouldAcceptRiffIdentifier(ReadOnlySpan<byte> identifier) => true;

        public bool ShouldAcceptChunk(string fourCc) => fourCc is "VP8X" or "VP8L" or "VP8 " or "EXIF" or "XMP ";

        public bool ShouldAcceptList(ReadOnlySpan<byte> fourCc) => false;

        public void ProcessChunk(string fourCc, byte[] payload)
        {
            if (fourCc == "EXIF")
                picture.AddExif(payload);
            else if (fourCc == "XMP ")
                picture.AddXmp(payload);
            else
                AddSize(fourCc, payload);
        }

        public void AddError(string errorMessage)
        {
        }

        private void AddSize(string fourCc, byte[] payload)
        {
            List<Directory> size = [];
            new WebPRiffHandler(size).ProcessChunk(fourCc, payload);
            picture.Add(size);
        }
    }
}
