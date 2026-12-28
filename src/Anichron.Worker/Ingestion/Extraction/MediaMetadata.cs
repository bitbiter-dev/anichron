using Anichron.Core.Domain;
using Anichron.Worker.Ingestion.Proxy;
using MetadataExtractor;
using MetadataExtractor.Formats.Bmp;
using MetadataExtractor.Formats.Gif;
using MetadataExtractor.Formats.Heif;
using MetadataExtractor.Formats.Jpeg;
using MetadataExtractor.Formats.Png;
using MetadataExtractor.Formats.Riff;
using MetadataExtractor.Formats.WebP;
using MetadataExtractor.IO;
using MetadataExtractor.Util;
using Directory = MetadataExtractor.Directory;

namespace Anichron.Worker.Ingestion.Extraction;

/// <summary>Reads a file's metadata as MetadataExtractor's directories.</summary>
/// <remarks>
/// A picture's metadata is read part by part, never through <see cref="ImageMetadataReader"/>: only the fields the Worker
/// uses, each once.
/// </remarks>
internal static class MediaMetadata
{
    private const int gifHeaderLength = 13;
    private const int largestBmpHeaderLength = 138;

    /// <summary>The directories of a photo or video.</summary>
    /// <param name="stream">The file, positioned at its start.</param>
    /// <param name="mediaType">What the item is. Its bytes alone decide whether it is read as a picture.</param>
    /// <exception cref="UnreadableImageException">The file is in no format the Worker reads for the media type.</exception>
    public static IReadOnlyList<Directory> Read(Stream stream, MediaType mediaType)
    {
        var type = FileTypeDetector.DetectFileType(stream);
        if (type is FileType.QuickTime or FileType.Mp4 or FileType.Avi && mediaType == MediaType.Video)
            return ImageMetadataReader.ReadMetadata(stream);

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

    private static void ReadWebp(Stream stream, PictureDirectories picture)
        => new RiffReader().ProcessRiff(new SequentialStreamReader(stream), new WebpChunks(picture));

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
        const string xmp = "XML:com.adobe.xmp";
        const string xmpProfile = PngMetadata.RawProfile + "xmp";
        const string iptcProfile = PngMetadata.RawProfile + "iptc";
        string[] keywords = [xmp, xmpProfile, iptcProfile, PngMetadata.RawProfile + "exif", PngMetadata.RawProfile + "APP1"];
        var read = new HashSet<string>();
        var types = new[] { PngChunkType.IHDR, PngChunkType.eXIf, PngChunkType.iTXt, PngChunkType.zTXt };
        foreach (var chunk in new PngChunkReader().Extract(new SequentialStreamReader(stream), types))
        {
            if (chunk.ChunkType == PngChunkType.IHDR)
                picture.Add([PngSize(new PngHeader(chunk.Bytes))]);
            else if (chunk.ChunkType == PngChunkType.eXIf)
                picture.AddExif(chunk.Bytes);
            else if (PngMetadata.KeywordOf(chunk.Bytes, keywords) is { } keyword && read.Add(keyword))
                AddText(keyword, PngMetadata.TextOf(chunk.ChunkType == PngChunkType.iTXt ? "iTXt"u8 : "zTXt"u8, chunk.Bytes));
        }

        void AddText(string keyword, byte[] text)
        {
            switch (keyword)
            {
                case xmp:
                    picture.AddXmp(text);
                    break;
                case xmpProfile:
                    picture.AddXmp(PngMetadata.FromHex(text));
                    break;
                case iptcProfile:
                    var iptc = PngMetadata.FromHex(text);
                    picture.AddIptc(iptc);
                    picture.AddPhotoshop(iptc);
                    break;
                default:
                    picture.AddExif(PngMetadata.FromHex(text));
                    break;
            }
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
        foreach (var extension in GifBlock.Extensions(gif).Where(extension => GifBlock.IsOf(gif.AsSpan(extension), "XMP DataXMP"u8)))
            picture.AddXmp(gif.AsSpan(extension));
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
