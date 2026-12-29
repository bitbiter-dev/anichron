using Anichron.Core.Domain;
using Anichron.Worker.Ingestion.Extraction;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Tests.Unit.Ingestion.Proxy;
using MetadataExtractor;
using MetadataExtractor.Formats.Avi;
using MetadataExtractor.Formats.Bmp;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Exif.Makernotes;
using MetadataExtractor.Formats.Gif;
using MetadataExtractor.Formats.Heif;
using MetadataExtractor.Formats.Iptc;
using MetadataExtractor.Formats.Jpeg;
using MetadataExtractor.Formats.Png;
using MetadataExtractor.Formats.QuickTime;
using MetadataExtractor.Formats.WebP;
using MetadataExtractor.Formats.Xmp;
using System.Text;
using System.Xml;
using XmpCore;
using static Anichron.Worker.Tests.Unit.Ingestion.ExifBlocks;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;
using static Anichron.Worker.Tests.Unit.Ingestion.JpegParts;
using static Anichron.Worker.Tests.Unit.Ingestion.XmpParts;
using Directory = MetadataExtractor.Directory;

namespace Anichron.Worker.Tests.Unit.Ingestion.Extraction;

public sealed class MediaMetadataTests
{
    private const string Day = "2026-10-30";
    private const string BurstId = "3F2504E0-4F89-11D3-9A0C-0305E82C3301";

    private static IReadOnlyList<Directory> Read(byte[] file, MediaType mediaType = MediaType.Image)
        => MediaMetadata.Read(new MemoryStream(file), mediaType);

    private static IReadOnlyList<Directory> ReadExif(params Field[] fields) => Read(WholeJpeg(ExifSegment(Block(fields))));

    private static T? Only<T>(IReadOnlyList<Directory> directories) where T : Directory => directories.OfType<T>().SingleOrDefault();

    private static string? ValueOf<T>(IReadOnlyList<Directory> directories, int tag) where T : Directory => Only<T>(directories)?.GetString(tag);

    private static string? MakeOf(IReadOnlyList<Directory> directories) => ValueOf<ExifIfd0Directory>(directories, ExifDirectoryBase.TagMake);

    private static string? ModelOf(IReadOnlyList<Directory> directories) => ValueOf<ExifIfd0Directory>(directories, ExifDirectoryBase.TagModel);

    private static string? XmpDay(IReadOnlyList<Directory> directories)
        => Only<XmpDirectory>(directories)?.XmpMeta?.GetPropertyString(XmpConstants.NsPhotoshop, "DateCreated");

    private static string? IptcDay(IReadOnlyList<Directory> directories) => ValueOf<IptcDirectory>(directories, IptcDirectory.TagDateCreated);

    private static IEnumerable<int> Tags<T>(IReadOnlyList<Directory> directories) where T : Directory
        => Only<T>(directories)!.Tags.Select(tag => tag.Type);

    private static byte[] XmpSegment(byte[] xmp) => Segment(0xE1, [.. "http://ns.adobe.com/xap/1.0/\0"u8, .. xmp]);

    private static byte[] PhotoshopSegment(params byte[][] blocks) => Segment(0xED, [.. "Photoshop 3.0\0"u8, .. blocks.SelectMany(block => block)]);

    private static byte[] Even(byte[] data) => [.. data, .. new byte[data.Length % 2]];

    private static byte[] IptcRecord(byte record, byte tag, string value)
        => [0x1C, record, tag, .. UInt16(value.Length), .. Encoding.ASCII.GetBytes(value)];

    private static byte[] IptcDated(string day) => IptcRecord(2, 55, day);

    private static byte[] Frame(byte marker, int width, int height) => Segment(marker, [8, .. UInt16(height), .. UInt16(width), 1, 1, 0x11, 0]);

    // ==========================================================================
    // EXIF
    // ==========================================================================

    [Fact]
    public void Read_Exif_KeepsOnlyTheFieldsTheWorkerUses()
    {
        var directories = ReadExif(
            Short(256, 40), Short(257, 30), Text(Make, "Aperture Co"), Text(Model, "One"), Short(Orientation, 6), Text(305, "Editor"),
            Nested(ExifPointer, Text(DateTimeOriginal, "2026:10:30 19:09:51"), Text(0x9011, "+13:00"), Text(LensModel, "50mm"), Short(0x8827, 100)),
            Nested(GpsPointer, Text(1, "S"), Rationals(2, 36, 51, 0), Text(3, "E"), Rationals(4, 174, 45, 36), Rationals(6, 12)));

        directories.Select(directory => directory.GetType()).Should().Equal(typeof(ExifIfd0Directory), typeof(ExifSubIfdDirectory), typeof(GpsDirectory));
        Tags<ExifIfd0Directory>(directories).Should().Equal(256, 257, Make, Model, Orientation);
        Tags<ExifSubIfdDirectory>(directories).Should().Equal(DateTimeOriginal, 0x9011, LensModel);
        Tags<GpsDirectory>(directories).Should().Equal(1, 2, 3, 4);
        (MakeOf(directories), ModelOf(directories)).Should().Be(("Aperture Co", "One"));
        ValueOf<ExifSubIfdDirectory>(directories, LensModel).Should().Be("50mm");
    }

    [Fact]
    public void Read_ExifFieldGivenAgain_KeepsTheFirst()
        => MakeOf(ReadExif([Text(Make, "First"), .. Enumerable.Repeat(Text(Make, "Later"), 500)])).Should().Be("First");

    [Fact]
    public void Read_ExifWithEveryEntryOnOneLargeValue_KeepsNoneButTheFields()
    {
        var entries = Enumerable.Range(0, 4000).Select(index => new Field((ushort)(40_000 + index), 1, 40_000, [8, 0, 0, 0])).ToArray();

        Tags<ExifIfd0Directory>(Read(Block([Text(Make, "First"), .. entries]).Concat(new byte[40_000]).ToArray())).Should().Equal(Make);
    }

    [Fact]
    public void Read_ExifDirectoryGivenAgain_KeepsTheFirst()
        => ValueOf<ExifSubIfdDirectory>(
                ReadExif(Nested(ExifPointer, Text(LensModel, "50mm")), Nested(ExifPointer, Text(LensModel, "85mm"))), LensModel)
            .Should().Be("50mm");

    [Fact]
    public void Read_ExifDirectoryThatPointsAtOthers_IsTheLastOneEntered()
        => ReadExif(Nested(SubIfds, Text(LensModel, "35mm")), Nested(ExifPointer, Nested(0xA005, Text(1, "R98"))))
            .Select(directory => directory.GetType()).Should().Equal(typeof(ExifIfd0Directory), typeof(ExifSubIfdDirectory));

    [Fact]
    public void Read_ExifWithAThumbnailDirectory_LeavesItOut()
    {
        var block = Block(Text(Make, "One"));
        BitConverter.GetBytes(block.Length).CopyTo(block, 8 + 2 + 12);

        Read(WholeJpeg(ExifSegment([.. block, .. Block(Short(Orientation, 6))[8..]])))
            .SelectMany(directory => directory.Tags).Select(tag => tag.Type).Should().Equal(ExifDirectoryBase.TagMake);
    }

    [Fact]
    public void Read_ExifWithARawFilesMarker_KeepsNoField()
    {
        const byte panasonic = 0x55;
        var block = Block(Text(Make, "One"));
        block[2] = panasonic;

        Read(WholeJpeg(ExifSegment(block))).SelectMany(directory => directory.Tags).Should().BeEmpty();
    }

    [Fact]
    public void Read_AppleMakerNote_KeepsTheBurstIdAlone()
    {
        var note = AppleNote((0x0B, BurstId), (0x15, "other"));

        var directories = ReadExif(Nested(ExifPointer, Bytes(MakerNote, note), Bytes(MakerNote, AppleNote((0x0B, "later")))));

        ValueOf<AppleMakernoteDirectory>(directories, AppleMakernoteDirectory.TagBurstUuid).Should().Be(BurstId);
        Tags<AppleMakernoteDirectory>(directories).Should().Equal(AppleMakernoteDirectory.TagBurstUuid);
    }

    [Theory]
    [InlineData("OLYMP\0\u0001\0\0\0\0\0")]
    [InlineData("Apple iO")]
    [InlineData("Apple iOSx\0\u0001MM\0\0\0\0\0\0")]
    public void Read_AnotherMakersNote_IsLeftOut(string note)
    {
        var directories = ReadExif(Nested(ExifPointer, Bytes(MakerNote, Encoding.ASCII.GetBytes(note)), Text(LensModel, "50mm")));

        directories.Select(directory => directory.GetType()).Should().Equal(typeof(ExifIfd0Directory), typeof(ExifSubIfdDirectory));
        Tags<ExifSubIfdDirectory>(directories).Should().Equal(LensModel);
    }

    [Fact]
    public void Read_MakerNoteOutsideItsDirectory_IsLeftOut()
        => Tags<ExifIfd0Directory>(ReadExif(Text(Make, "One"), Bytes(MakerNote, AppleNote((0x0B, BurstId))))).Should().Equal(Make);

    [Fact]
    public void Read_MetadataInsideExif_IsRead()
    {
        var directories = ReadExif(
            Bytes(Xmp, XmpDated(Day)), Bytes(Iptc, IptcDated("20261030")),
            Bytes(Photoshop, PngParts.Photoshop(1058, Even(Block(Text(Make, "Inner"), Nested(ExifPointer, Text(LensModel, "50mm")))))),
            Text(Make, "Outer"));

        (XmpDay(directories), IptcDay(directories), MakeOf(directories), ValueOf<ExifSubIfdDirectory>(directories, LensModel))
            .Should().Be((Day, "20261030", "Outer", "50mm"));
    }

    [Fact]
    public void Read_PhotoshopBlocksInsideExifInsideOthers_AreLeftOut()
    {
        var innermost = PngParts.Photoshop(1060, Even(XmpDated(Day)));
        var inner = Block(Text(Make, "Inner"), Bytes(Photoshop, innermost));

        var directories = Read(WholeJpeg(PhotoshopSegment(PngParts.Photoshop(1058, Even(inner)))));

        directories.Should().ContainSingle();
        MakeOf(directories).Should().Be("Inner");
    }

    // An offset past what an int holds, no more than the byte order, a byte order that is none, and a version that is none.
    public static TheoryData<byte[]> BrokenExif
        => [Hex("49492A00 FFFFFFFF"), Hex("4949"), Hex("58582A00 08000000"), Hex("49499900 08000000")];

    [Theory]
    [MemberData(nameof(BrokenExif))]
    public void Read_BrokenExif_LeavesTheRest(byte[] exif)
        => ValueOf<JpegDirectory>(Read(WholeJpeg(ExifSegment(exif), Frame(0xC0, 40, 30))), JpegDirectory.TagImageWidth).Should().Be("40");

    [Fact]
    public void Read_ExifThatBreaksOff_KeepsWhatIsBefore()
        => MakeOf(ReadExif(Text(Make, "One"), Nested(ExifPointer, Bytes(MakerNote, [.. "Apple iOS\0\0\u0001MM\0"u8])))).Should().Be("One");

    [Fact]
    public void Read_SeveralExifBlocks_KeepsTheFirstOfEachDirectory()
    {
        var directories = Read(WholeJpeg(
            ExifSegment(Block(Text(Make, "First"))),
            ExifSegment(Block(Text(Make, "Later"), Text(Model, "Later"), Nested(ExifPointer, Text(LensModel, "50mm"))))));

        (MakeOf(directories), ModelOf(directories), ValueOf<ExifSubIfdDirectory>(directories, LensModel)).Should().Be(("First", null, "50mm"));
    }

    // ==========================================================================
    // XMP
    // ==========================================================================

    private static byte[] GifWith(params byte[][] packets)
        => [.. "GIF89a"u8, 40, 0, 30, 0, 0, 0, 0, .. Hex("2C 0000 0000 0100 0100 00 02 02 4401 00"), .. packets.SelectMany(GifXmp), 0x3B];

    private static byte[] GifXmp(byte[] xmp)
        => [.. Hex("21FF 0B"), .. "XMP DataXMP"u8, .. xmp, 1, .. Enumerable.Range(0, 256).Select(value => (byte)(255 - value)), 0];

    private static byte[] PngWith(params byte[][] chunks)
        => [.. Hex("89504E470D0A1A0A"), .. PngParts.Chunk("IHDR", [.. UInt32(40), .. UInt32(30), 8, 0, 0, 0, 0]), .. chunks.SelectMany(chunk => chunk), .. PngParts.Chunk("IEND")];

    public static TheoryData<string> Carriers => ["JPEG", "PNG", "WebP", "GIF", "TIFF", "HEIF", "Photoshop"];

    private static byte[] Carrying(string carrier, byte[] xmp) => carrier switch
    {
        "JPEG" => WholeJpeg(XmpSegment(xmp)),
        "PNG" => PngWith(PngParts.InternationalText("XML:com.adobe.xmp", Encoding.UTF8.GetString(xmp))),
        "WebP" => WebpParts.Riff(WebpParts.Chunk("XMP ", xmp)),
        "GIF" => GifWith(xmp),
        "TIFF" => Block(Bytes(Xmp, xmp)),
        "HEIF" => HeifItems.File([new("mime", xmp)]),
        _ => WholeJpeg(PhotoshopSegment(PngParts.Photoshop(1060, Even(xmp)))),
    };

    [Theory]
    [MemberData(nameof(Carriers))]
    public void Read_XmpWithThousandsOfProperties_HandsOnTheDateAlone(string carrier)
    {
        var directories = Read(Carrying(carrier, CrowdedXmp(Day)));

        XmpDay(directories).Should().Be(Day);
        Only<XmpDirectory>(directories)!.GetXmpProperties().Should().ContainSingle();
    }

    [Theory]
    [MemberData(nameof(Carriers))]
    public void Read_XmpWithoutADate_HandsNothingOn(string carrier)
        => Only<XmpDirectory>(Read(Carrying(carrier, Encoding.UTF8.GetBytes("<x:xmpmeta xmlns:x='adobe:ns:meta/'/>")))).Should().BeNull();

    [Theory]
    [MemberData(nameof(Carriers))]
    public void Read_BrokenXmpWithoutADate_CostsNoException(string carrier)
        => ThrownExceptions.CountIn<XmlException>(() => Read(Carrying(carrier, [.. "<x:xmpmeta"u8]))).Should().Be(0);

    [Fact]
    public void Read_SeveralDatedXmpPackets_KeepsTheFirst()
        => XmpDay(Read(WholeJpeg(XmpSegment(XmpDated(Day)), XmpSegment(XmpDated("2020-01-01"))))).Should().Be(Day);

    [Fact]
    public void Read_App1ThatIsNeitherExifNorXmp_IsLeftOut()
        => Read(WholeJpeg(Segment(0xE1, [.. "http://ns.adobe.com/xap/2.0/\0"u8, .. XmpDated(Day)]))).Should().BeEmpty();

    // ==========================================================================
    // IPTC and Photoshop
    // ==========================================================================

    private static IReadOnlyList<Directory> ReadIptc(params byte[][] records) => Read(WholeJpeg(Segment(0xED, [.. records.SelectMany(record => record)])));

    [Fact]
    public void Read_Iptc_KeepsOnlyTheFirstDateAndTime()
    {
        var directories = ReadIptc(
            IptcRecord(1, 55, "x"), IptcRecord(2, 5, "Title"), IptcDated("20261030"), IptcRecord(2, 60, "190951+1300"), IptcDated("20200101"), IptcRecord(2, 60, "000000"));

        Tags<IptcDirectory>(directories).Should().Equal(IptcDirectory.TagDateCreated, IptcDirectory.TagTimeCreated);
        (IptcDay(directories), ValueOf<IptcDirectory>(directories, IptcDirectory.TagTimeCreated)).Should().Be(("20261030", "190951+1300"));
    }

    [Fact]
    public void Read_IptcBlockWithATimeAlone_LeavesTheDateToTheNext()
        => IptcDay(Read(WholeJpeg(Segment(0xED, IptcRecord(2, 60, "190951")), Segment(0xED, IptcDated("20261030"))))).Should().Be("20261030");

    [Theory]
    [InlineData("1C 02 05 0001 41")]
    [InlineData("1C 02 37 0002 41")]
    [InlineData("1C 02 37 00")]
    [InlineData("1C 02 05 8004 00000000 1C 02 37 0001 41")]
    [InlineData("00 1C 02 37 0001 41")]
    public void Read_IptcWithoutADateItCanReach_HandsNothingOn(string iptc)
        => Read(WholeJpeg(Segment(0xED, Hex(iptc)))).Should().BeEmpty();

    [Fact]
    public void Read_IptcRecordOfNoLength_IsPassed()
        => IptcDay(ReadIptc(IptcRecord(2, 5, ""), IptcDated("20261030"))).Should().Be("20261030");

    [Fact]
    public void Read_IptcRecordCutShortAfterADate_KeepsTheDate()
        => IptcDay(ReadIptc(IptcDated("20261030"), Hex("1C 02 3C 7FFF 41"))).Should().Be("20261030");

    [Fact]
    public void Read_PhotoshopBlocks_AreReadByTheirKind()
    {
        var directories = Read(WholeJpeg(PhotoshopSegment(
            PngParts.Photoshop(1000, IptcDated("20200101")[..^1]), PngParts.Photoshop(1028, Even(IptcDated("20261030"))),
            PngParts.Photoshop(1058, Even(Block(Text(Make, "One")))), PngParts.Photoshop(1060, Even(XmpDated(Day))))));

        (IptcDay(directories), MakeOf(directories), XmpDay(directories)).Should().Be(("20261030", "One", Day));
    }

    [Theory]
    [InlineData("MeSa")]
    [InlineData("AgHg")]
    public void Read_PhotoshopBlockOfAnotherSignature_IsPassed(string signature)
    {
        byte[] other = [.. Encoding.ASCII.GetBytes(signature), .. PngParts.Photoshop(1028, Even(IptcDated("20200101")))[4..]];

        IptcDay(Read(WholeJpeg(PhotoshopSegment(other, other, PngParts.Photoshop(1028, Even(IptcDated("20261030"))))))).Should().Be("20261030");
        Read(WholeJpeg(PhotoshopSegment(other))).Should().BeEmpty();
    }

    [Fact]
    public void Read_App13OfAnotherKind_IsLeftOut()
        => Read(WholeJpeg(Segment(0xED, [.. "Photoshop 2.5\0"u8, .. PngParts.Photoshop(1060, Even(XmpDated(Day)))]))).Should().BeEmpty();

    // ==========================================================================
    // The formats
    // ==========================================================================

    private static (Type Type, int Width, int Height) Size(byte[] file, int width, int height)
    {
        var directory = Read(file).Should().ContainSingle().Which;
        return (directory.GetType(), directory.GetInt32(width), directory.GetInt32(height));
    }

    [Theory]
    [InlineData(0xC0)]
    [InlineData(0xC2)]
    [InlineData(0xCF)]
    public void Read_Jpeg_KeepsItsFirstFramesSize(byte marker)
        => Size(WholeJpeg(Frame(marker, 40, 30), Frame(marker, 4, 3)), JpegDirectory.TagImageWidth, JpegDirectory.TagImageHeight)
            .Should().Be((typeof(JpegDirectory), 40, 30));

    [Fact]
    public void Read_Png_KeepsItsSizeAlone()
    {
        var file = PngWith(PngParts.Chunk("tEXt", [.. "Title\0a"u8]), PngParts.Chunk("iCCP", [.. "a\0\0"u8]), PngParts.InternationalText("Title", "a"));

        Size(file, PngDirectory.TagImageWidth, PngDirectory.TagImageHeight).Should().Be((typeof(PngDirectory), 40, 30));
    }

    [Theory]
    [InlineData("exif")]
    [InlineData("APP1")]
    public void Read_PngExifInAText_IsRead(string type)
        => MakeOf(Read(PngWith(PngParts.CompressedText($"Raw profile type {type}", PngParts.RawProfile(type, [.. "Exif\0\0"u8, .. Block(Text(Make, "One"))])))))
            .Should().Be("One");

    [Fact]
    public void Read_PngExifChunk_IsRead()
        => MakeOf(Read(PngWith(PngParts.Chunk("eXIf", Block(Text(Make, "One")))))).Should().Be("One");

    [Fact]
    public void Read_PngXmpProfile_IsRead()
        => XmpDay(Read(PngWith(PngParts.CompressedText("Raw profile type xmp", PngParts.RawProfile("xmp", XmpDated(Day)))))).Should().Be(Day);

    [Fact]
    public void Read_PngIptcProfile_IsReadBareOrInPhotoshopBlocks()
    {
        static byte[] With(byte[] profile) => PngWith(PngParts.CompressedText("Raw profile type iptc", PngParts.RawProfile("iptc", profile)));

        IptcDay(Read(With(IptcDated("20261030")))).Should().Be("20261030");
        IptcDay(Read(With(PngParts.Photoshop(1028, Even(IptcDated("20261030")))))).Should().Be("20261030");
    }

    [Fact]
    public void Read_PngXmpInACompressedInternationalText_IsRead()
        => XmpDay(Read(PngWith(PngParts.CompressedInternationalText("XML:com.adobe.xmp", Encoding.UTF8.GetString(XmpDated(Day)))))).Should().Be(Day);

    [Theory]
    [InlineData("\u0001")]
    [InlineData("\u0001\u0001\0\0")]
    [InlineData("\u0002\0\0\0")]
    public void Read_PngTextCompressedInNoKnownWay_IsLeftOut(string header)
        => XmpDay(Read(PngWith(PngParts.Chunk("iTXt", [.. Encoding.Latin1.GetBytes("XML:com.adobe.xmp\0" + header), .. XmpDated(Day)])))).Should().BeNull();

    [Fact]
    public void Read_PngTextGivenAgain_IsReadOnce()
        => Read(PngWith(
                PngParts.InternationalText("XML:com.adobe.xmp", "<none/>"),
                PngParts.InternationalText("XML:com.adobe.xmp", Encoding.UTF8.GetString(XmpDated(Day)))))
            .Should().ContainSingle().Which.Should().BeOfType<PngDirectory>();

    [Fact]
    public void Read_Gif_KeepsItsSizeAlone()
        => Size(
                [.. "GIF89a"u8, 40, 0, 30, 0, 0, 0, 0, .. Hex("21FE 01 41 00 21F9 04 00000000 00 2C 0000 0000 0100 0100 00 02 02 4401 00 3B")],
                GifHeaderDirectory.TagImageWidth, GifHeaderDirectory.TagImageHeight)
            .Should().Be((typeof(GifHeaderDirectory), 40, 30));

    [Fact]
    public void Read_GifWithoutItsTrailer_IsRead()
        => XmpDay(Read(GifWith(XmpDated(Day))[..^1])).Should().Be(Day);

    [Fact]
    public void Read_GifWithoutItsTrailerOrXmp_KeepsItsSize()
        => Read(GifWith()[..^1]).Should().ContainSingle().Which.Should().BeOfType<GifHeaderDirectory>();

    [Fact]
    public void Read_GifXmpAfterOneWithoutADate_IsRead()
        => XmpDay(Read(GifWith([.. "<x:xmpmeta xmlns:x='adobe:ns:meta/'/>"u8], XmpDated(Day)))).Should().Be(Day);

    [Fact]
    public void Read_GifWithManyBrokenPacketsThatNameADate_OpensOne()
        => ThrownExceptions.CountIn<XmlException>(() => Read(GifWith([.. Enumerable.Repeat<byte[]>([.. "<DateCreated"u8], 50)]))).Should().Be(1);

    [Fact]
    public void Read_GifXmpAfterItsTrailer_IsLeftOut()
        => XmpDay(Read([.. "GIF89a"u8, 40, 0, 30, 0, 0, 0, 0, 0x3B, .. GifWith(XmpDated(Day))[13..]])).Should().BeNull();

    [Fact]
    public void Read_GifCutInItsHeader_HasNoSize()
        => Read([.. "GIF89a"u8, 40, 0]).OfType<GifHeaderDirectory>().Should().NotContain(header => header.ContainsTag(GifHeaderDirectory.TagImageHeight));

    public static TheoryData<string, byte[]> WebpPictures => new()
    {
        { "VP8X", Hex("00000000 270000 1D0000") },
        { "VP8L", Hex("2F 27 40 07 00") },
        { "VP8 ", Hex("000000 9D012A 2800 1E00") },
    };

    [Theory]
    [MemberData(nameof(WebpPictures))]
    public void Read_Webp_KeepsItsSizeAlone(string chunk, byte[] body)
        => Size(
                WebpParts.Riff(WebpParts.Chunk(chunk, body), WebpParts.Chunk("ICCP", new byte[200]), WebpParts.Chunk("LIST", [.. "abcd"u8, .. WebpParts.Chunk("XMP ", XmpDated(Day)), .. new byte[10]])),
                WebPDirectory.TagImageWidth, WebPDirectory.TagImageHeight)
            .Should().Be((typeof(WebPDirectory), 40, 30));

    [Theory]
    [InlineData("Exif\0\0")]
    [InlineData("")]
    public void Read_WebpExif_IsReadWithOrWithoutItsHeader(string header)
        => MakeOf(Read(WebpParts.Riff(WebpParts.Chunk("EXIF", [.. Encoding.ASCII.GetBytes(header), .. Block(Text(Make, "One"))])))).Should().Be("One");

    [Fact]
    public void Read_WebpExif_KeepsOnlyTheFieldsTheWorkerUses()
        => Tags<ExifIfd0Directory>(Read(WebpParts.Riff(WebpParts.Chunk("EXIF", Block(Text(Make, "One"), Text(305, "Editor")))))).Should().Equal(Make);

    [Fact]
    public void Read_WebpCutInAChunk_KeepsWhatIsBefore()
        => MakeOf(Read(WebpParts.Riff(WebpParts.Chunk("EXIF", Block(Text(Make, "One"))), [.. "XMP "u8, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0]))).Should().Be("One");

    // ==========================================================================
    // Chunks longer than the rest of the file
    // ==========================================================================

    private static byte[] RiffOfTwoGigabytes(string type, params byte[][] chunks)
        => [.. "RIFF"u8, .. BitConverter.GetBytes(int.MaxValue), .. Encoding.ASCII.GetBytes(type), .. chunks.SelectMany(chunk => chunk)];

    private static byte[] RiffChunkDeclaring(string name, int length, byte[] body)
        => [.. Encoding.ASCII.GetBytes(name), .. BitConverter.GetBytes(length), .. body];

    [Theory]
    [InlineData("AVI ", "strh", 0x7FFFFF00)]
    [InlineData("AVI ", "IDIT", 41)]
    [InlineData("WEBP", "VP8X", 0x7FFFFF00)]
    [InlineData("WEBP", "EXIF", 41)]
    public void Read_RiffChunkLongerThanTheRestOfTheFile_IsRefusedInsteadOfRead(string type, string chunk, int length)
    {
        var file = RiffOfTwoGigabytes(type, RiffChunkDeclaring(chunk, length, new byte[40]));

        ThrownExceptions.CountIn<ImageProcessingException>(() => Read(file, MediaType.Video)).Should().Be(1);
        ThrownExceptions.CountIn<IOException>(() => Read(file, MediaType.Video)).Should().Be(0, "the reader never came to the end of the file");
        Read(file, MediaType.Video).Should().BeEmpty();
    }

    [Theory]
    [InlineData("eXIf", 0x7FFFFF00)]
    [InlineData("iTXt", 41)]
    [InlineData("IDAT", 0x7FFFFF00)]
    public void Read_PngChunkLongerThanTheRestOfTheFile_IsRefusedInsteadOfRead(string chunk, int length)
    {
        byte[] file = [.. PngWith()[..^PngParts.Framing], .. UInt32((uint)length), .. Encoding.ASCII.GetBytes(chunk), .. new byte[40]];

        var read = () => Read(file);

        read.Should().Throw<ImageProcessingException>().WithMessage($"A part of {length} bytes ends after the file.");
    }

    [Fact]
    public void Read_WebpChunkThatEndsWithTheFile_IsRead()
    {
        var exif = Block(Text(Make, "One"));

        MakeOf(Read(RiffOfTwoGigabytes("WEBP", RiffChunkDeclaring("EXIF", exif.Length, exif)))).Should().Be("One");
    }

    [Fact]
    public void Read_PngCutBetweenChunks_IsRefused()
    {
        var read = () => Read(PngWith()[..^PngParts.Framing]);

        read.Should().Throw<ImageProcessingException>().WithMessage("A part of 4 bytes ends after the file.");
    }

    [Fact]
    public void Read_BmpWithAColourProfile_KeepsItsSizeAlone()
    {
        var file = new byte[2000];
        "BM"u8.CopyTo(file);
        BitConverter.GetBytes(124).CopyTo(file, 14);
        BitConverter.GetBytes(40).CopyTo(file, 18);
        BitConverter.GetBytes(30).CopyTo(file, 22);
        "DEBM"u8.CopyTo(file.AsSpan(14 + 56));
        BitConverter.GetBytes(124).CopyTo(file, 14 + 112);
        BitConverter.GetBytes(1000).CopyTo(file, 14 + 116);

        Size(file, BmpHeaderDirectory.TagImageWidth, BmpHeaderDirectory.TagImageHeight).Should().Be((typeof(BmpHeaderDirectory), 40, 30));
    }

    [Fact]
    public void Read_BmpShorterThanItsLargestHeader_IsRead()
        => Size(
                [.. "BM"u8, .. new byte[12], 12, 0, 0, 0, 40, 0, 30, 0, 1, 0, 24, 0], BmpHeaderDirectory.TagImageWidth, BmpHeaderDirectory.TagImageHeight)
            .Should().Be((typeof(BmpHeaderDirectory), 40, 30));

    [Fact]
    public void Read_Tiff_IsReadAsExif()
        => MakeOf(Read(Block(Text(Make, "One")))).Should().Be("One");

    [Fact]
    public void Read_TiffWithPhotoshopBlocks_ReadsThem()
        => XmpDay(Read(Block(Bytes(Photoshop, PngParts.Photoshop(1060, Even(XmpDated(Day))))))).Should().Be(Day);

    [Fact]
    public void Read_TiffMarkedAsACanonOriginal_IsReadAsATiff()
        => MakeOf(Read([.. Hex("49492A00 10000000 4352 0200 00000000 0100 0F01 0200 02000000 41000000 00000000")])).Should().Be("A");

    [Fact]
    public void Read_BrokenTiff_IsRefused()
        => FluentActions.Invoking(() => Read(Hex("49492A00 FFFFFFFF"))).Should().Throw<OverflowException>();

    [Theory]
    [InlineData("8BPS\0\u0001")]
    [InlineData("not an image, nor a video")]
    public void Read_FormatTheWorkerDoesNotAccept_IsRefused(string content)
        => FluentActions.Invoking(() => Read(Encoding.ASCII.GetBytes(content), MediaType.Video))
            .Should().Throw<UnreadableImageException>().WithMessage("The file is in no format the Worker reads metadata from.");

    [Theory]
    [InlineData("exif-landscape.mov", typeof(QuickTimeMovieHeaderDirectory))]
    [InlineData("exif-clip.mp4", typeof(QuickTimeMovieHeaderDirectory))]
    [InlineData("exif-clip.avi", typeof(AviDirectory))]
    public void Read_Video_IsReadOnlyForAVideoItem(string name, Type directory)
    {
        Read(EmbeddedFixtures.Read(name), MediaType.Video).Should().Contain(read => read.GetType() == directory);
        FluentActions.Invoking(() => Read(EmbeddedFixtures.Read(name))).Should().Throw<UnreadableImageException>();
    }

    [Fact]
    public void Read_PictureNamedAsAVideo_IsReadAsAPicture()
        => MakeOf(Read(WholeJpeg(ExifSegment(Block(Text(Make, "One")))), MediaType.Video)).Should().Be("One");

    // ==========================================================================
    // HEIF
    // ==========================================================================

    private static readonly byte[] exifItem = [0, 0, 0, 6, .. "Exif\0\0"u8, .. Block(Text(Make, "One"))];

    [Fact]
    public void Read_Heif_KeepsItsSizeAndMetadata()
    {
        var directories = Read(HeifItems.File([new("Exif", exifItem), new("mime", XmpDated(Day))], size: (40, 30)));

        directories.Select(directory => directory.GetType()).Should().Equal(typeof(HeicImagePropertiesDirectory), typeof(ExifIfd0Directory), typeof(XmpDirectory));
        directories[0].Name.Should().Be("HEIC Primary Item Properties");
        (directories[0].GetInt32(HeicImagePropertiesDirectory.TagImageWidth), directories[0].GetInt32(HeicImagePropertiesDirectory.TagImageHeight)).Should().Be((40, 30));
        (MakeOf(directories), XmpDay(directories)).Should().Be(("One", Day));
    }

    public static TheoryData<string, byte[]> ExifItems => new()
    {
        { "no header before the block", [0, 0, 0, 0, .. Block(Text(Make, "One"))] },
        { "no offset", Block(Text(Make, "One")) },
        { "no offset, big-endian", Hex("4D4D002A 00000008 0001 010F 0002 00000004 4F6E6500 00000000") },
    };

    [Theory]
    [MemberData(nameof(ExifItems))]
    public void Read_HeifExif_IsReadHoweverItStarts(string _, byte[] item)
        => MakeOf(Read(HeifItems.File([new("Exif", item)]))).Should().Be("One");

    [Theory]
    [InlineData("")]
    [InlineData("000000")]
    [InlineData("00000005 00000000")]
    [InlineData("FFFFFFFF 00000000")]
    [InlineData("00000004 00000000")]
    public void Read_HeifExifWithNothingAtItsOffset_IsLeftOut(string item)
        => Read(HeifItems.File([new("Exif", Hex(item)), new("mime", XmpDated(Day))])).Should().ContainSingle().Which.Should().BeOfType<XmpDirectory>();

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(1, 0, 0)]
    [InlineData(1, 4, 4)]
    [InlineData(2, 8, 8)]
    public void Read_HeifItemLocationsOfEveryKind_AreFound(byte version, int baseSize, int indexSize)
        => XmpDay(Read(HeifItems.File(
                [new("hvc1", [1, 2, 3]) { Pieces = 3 }, new("mime", XmpDated("2020-01-01")) { Pieces = 2 }, new("mime", XmpDated(Day))], version: version, baseSize: baseSize, indexSize: indexSize)))
            .Should().Be(Day);

    [Fact]
    public void Read_HeifItemOutsideTheFileData_IsLeftOut()
        => Read(HeifItems.File([new("mime", XmpDated(Day)) { Construction = 1 }], version: 1)).Should().BeEmpty();

    [Fact]
    public void Read_HeifWithSeveralItemsOfAKind_ReadsOnlyTheFirstInTheFile()
    {
        var items = new HeifItems.Item[] { new("mime", XmpDated(Day)), new("mime", XmpDated("2020-01-01")) };

        XmpDay(Read(HeifItems.File(items))).Should().Be(Day);
        XmpDay(Read(HeifItems.File(items, listedBackwards: true))).Should().Be(Day);
    }

    [Theory]
    [InlineData(0u, 1)]
    [InlineData(1u, 0)]
    [InlineData(uint.MaxValue, 0)]
    public void Read_HeifItemPastTheEndOfTheFile_IsLeftOut(uint offsetPastTheEnd, int length)
    {
        var file = HeifItems.File([new("mime", XmpDated(Day))], size: (40, 30), place: end => (offsetPastTheEnd == uint.MaxValue ? offsetPastTheEnd : end + offsetPastTheEnd, (uint)length));

        Read(file).Should().ContainSingle().Which.Should().BeOfType<HeicImagePropertiesDirectory>();
    }

    [Fact]
    public void Read_HeifItemListedAgain_KeepsItsFirstTypeAndPlace()
    {
        var first = XmpDated(Day);
        var later = XmpDated("2020-01-01");

        XmpDay(Read(HeifItems.File([new("mime", first), new("Exif", later) { Id = 1 }]))).Should().Be(Day);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void Read_HeifItemEntriesOfOtherVersions_AreReadWhenTheyNameAType(byte entryVersion)
        => XmpDay(Read(HeifItems.File([new("mime", XmpDated(Day))], entryVersion: entryVersion))).Should().Be(entryVersion == 3 ? Day : null);

    [Fact]
    public void Read_HeifNumbersOfAnUnknownSize_LeaveTheItemsOut()
        => Read(HeifItems.File([new("mime", XmpDated(Day))], size: (40, 30), sizes: 0x2400)).Should().ContainSingle()
            .Which.Should().BeOfType<HeicImagePropertiesDirectory>();

    [Theory]
    [InlineData(HeifItemTable.ItemLimit, 1)]
    [InlineData(1, HeifItemTable.ItemLimit)]
    public void Read_HeifWithAsManyItemsAsItsDecoderReads_IsRead(int listings, int locations)
        => XmpDay(Read(HeifItems.File([new("mime", XmpDated(Day))], listings: listings, locations: locations))).Should().Be(Day);

    [Theory]
    [InlineData(HeifItemTable.ItemLimit + 1, 1)]
    [InlineData(1, HeifItemTable.ItemLimit + 1)]
    public void Read_HeifWithMoreItemsThanItsDecoderReads_IsRefused(int listings, int locations)
        => FluentActions.Invoking(() => Read(HeifItems.File([new("mime", XmpDated(Day))], listings: listings, locations: locations)))
            .Should().Throw<UnreadableImageException>().WithMessage("The HEIF lists more than the 1000 items its decoder reads.");

    [Fact]
    public void Read_HeifWithAMetaBoxTooShortForItsVersion_KeepsWhatTheOtherHolds()
        => XmpDay(Read([.. HeifItems.File([new("mime", XmpDated(Day))]), .. Box("meta"), .. Box("mdat", new byte[16])])).Should().Be(Day);

    [Fact]
    public void Read_HeifPlaceThatCannotBeRead_KeepsTheOnesBeforeIt()
    {
        var day = XmpDated(Day);
        var list = FullBox("iinf", 0, 0, UInt16(1), FullBox("infe", 2, 0, UInt16(1), UInt16(0), "mime"u8.ToArray(), [0]));
        var file = Box("ftyp", "heic"u8.ToArray(), new byte[4], "mif1heic"u8.ToArray());
        XmpDay(Read(Whole(Whole(0).Length - day.Length))).Should().Be(Day);

        byte[] Whole(int at)
        {
            return
            [
                .. file,
                .. FullBox("meta", 0, 0, list, FullBox("iloc", 0, 0, UInt16(0x4400), UInt16(2), UInt16(1), UInt16(0), UInt16(1), UInt32((uint)at), UInt32((uint)day.Length))),
                .. day,
            ];
        }
    }
}
