using Anichron.Core.Domain;
using Anichron.Worker.Ingestion.Extraction;
using Anichron.Worker.Ingestion.Middlewares;
using Anichron.Worker.Tests.Unit.Ingestion.Proxy;
using MetadataExtractor;
using MetadataExtractor.Formats.QuickTime;
using MetadataExtractor.Formats.Xmp;
using Microsoft.Extensions.Logging.Testing;
using NodaTime;
using static Anichron.Worker.Tests.Unit.Ingestion.ExifBlocks;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;
using static Anichron.Worker.Tests.Unit.Ingestion.QuickTimeFiles;
using static Anichron.Worker.Tests.Unit.Ingestion.XmpParts;
using Directory = MetadataExtractor.Directory;

namespace Anichron.Worker.Tests.Unit.Ingestion.Extraction;

public sealed class VideoMetadataTests
{
    private const int mebibyte = 1 << 20;

    private static IReadOnlyList<Directory> Read(byte[] file) => MediaMetadata.Read(new MemoryStream(file), MediaType.Video);

    private static ExtractedMedia Extracted(IReadOnlyList<Directory> directories)
        => new MetadataExtractionMiddleware(new FakeLogger<MetadataExtractionMiddleware>()).Extract(directories, HeifPrimaryItem.None, MediaType.Video);

    private static ExtractedMedia Extracted(byte[] file) => Extracted(Read(file));

    private static long AllocatedReading(byte[] file)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        Read(file);
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private static byte[] CanonBox(params byte[][] boxes) => Box("uuid", [Hex("85C0B687820F11E08111F4CE462B6A48"), .. boxes]);

    // ==========================================================================
    // Real files
    // ==========================================================================

    [Theory]
    [InlineData("exif-landscape.mov")]
    [InlineData("exif-portrait.mov")]
    [InlineData("apple-creationdate.mov")]
    [InlineData("exif-clip.mp4")]
    [InlineData("exif-clip.m4v")]
    public void Read_Video_GivesWhatTheLibrarysWholeReaderGives(string name)
    {
        var file = EmbeddedFixtures.Read(name);

        Extracted(file).Should().Be(Extracted(ImageMetadataReader.ReadMetadata(new MemoryStream(file))));
    }

    // ==========================================================================
    // XMP
    // ==========================================================================

    public static TheoryData<string> XmpCarriers => ["uuid", "udta", "Canon"];

    private static byte[] CarryingXmp(string carrier) => carrier switch
    {
        "uuid" => [.. Box("ftyp", Utf8("qt  "), new byte[4], Utf8("qt  ")), .. Box("uuid", Hex("BE7ACFCB97A942E89C71999491E3AFAC"), CrowdedXmp("2026-10-30")), .. Box("moov", MovieHeader())],
        "udta" => QuickTimeWith(Box("udta", Box("XMP_", CrowdedXmp("2026-10-30"))), MovieHeader()),
        _ => QuickTimeWith(CanonBox(Box("CMT1", Block(Bytes(Xmp, CrowdedXmp("2026-10-30"))))), MovieHeader()),
    };

    [Theory]
    [MemberData(nameof(XmpCarriers))]
    public void Read_VideoWithXmp_HandsNoneOnAndKeepsTheRest(string carrier)
    {
        var directories = Read(CarryingXmp(carrier));

        directories.OfType<XmpDirectory>().Should().BeEmpty();
        directories.OfType<QuickTimeMovieHeaderDirectory>().Should().ContainSingle();
    }

    // ==========================================================================
    // Headers
    // ==========================================================================

    private static byte[] Track(ushort width, ushort height)
        => Box("trak", Box("tkhd", new byte[40], UInt32(0x10000), new byte[12], UInt32(0x10000), new byte[12], UInt32(0x40000000), UInt16(width), new byte[2], UInt16(height), new byte[2]));

    private static byte[] LongTrack(ushort width, ushort height)
        => Box("trak", Box("tkhd", UInt32(0x01000007), new byte[48], new byte[4], UInt32(0x10000), new byte[4], UInt32(0xFFFF0000), new byte[16], UInt32(0x40000000), UInt16(width), new byte[2], UInt16(height), new byte[2]));

    [Fact]
    public void Read_TrackWith64BitTimes_HasItsSizeAndRotation()
    {
        var description = Extracted(QuickTimeWith(LongMovieHeader(1000, 0, 4000), LongTrack(640, 480))).Description;

        (description.Width, description.Height, description.Orientation).Should().Be((640, 480, 6));
    }

    [Fact]
    public void Read_SecondMovieHeader_IsLeftOut()
        => Extracted(QuickTime(MovieHeader(duration: 9000))).Description.DurationInSeconds.Should().Be(4);

    [Fact]
    public void Read_MovieHeaderWithoutATimeScale_KeepsItsDate()
    {
        var extracted = Extracted(QuickTimeWith(MovieHeader(timeScale: 0)));

        extracted.Recorded.Should().BeOfType<RecordedDate.Moment>();
        extracted.Description.DurationInSeconds.Should().BeNull();
    }

    [Fact]
    public void Read_MovieHeaderCutAfterItsDate_KeepsTheDateAndWhatFollows()
    {
        var extracted = Extracted(QuickTimeWith(Box("mvhd", new byte[4], UInt32(3_876_185_441)), Track(640, 480)));

        extracted.Recorded.Should().Be(new RecordedDate.Moment(Instant.FromUtc(2026, 10, 30, 6, 10, 41)));
        (extracted.Description.Width, extracted.Description.Height, extracted.Description.DurationInSeconds).Should().Be((640, 480, null));
    }

    [Fact]
    public void Read_SeveralTracks_TakesTheSizeOfTheFirstThatHasOne()
    {
        var directories = Read(QuickTime(Track(0, 0), Track(0, 480), Track(640, 480), Track(320, 240)));

        directories.OfType<QuickTimeTrackHeaderDirectory>().Should().ContainSingle();
        (Extracted(directories).Description.Width, Extracted(directories).Description.Height).Should().Be((640, 480));
    }

    [Fact]
    public void Read_TrackHeaderOutsideATrack_IsLeftOut()
        => Read(QuickTime(Box("free", Track(640, 480)), Box("trak", Box("free", Track(640, 480)[16..])))).OfType<QuickTimeTrackHeaderDirectory>().Should().BeEmpty();

    // ==========================================================================
    // Metadata items
    // ==========================================================================

    private const string Place = "+12.5000-045.2500/";

    private static byte[] Handler(string type) => Box("hdlr", new byte[8], Utf8(type), new byte[13]);

    private static byte[] LocationAt(string text) => Box("\u00a9xyz", UInt16(text.Length), new byte[2], Utf8(text));

    private static (double?, double?) PositionOf(byte[] file)
    {
        var description = Extracted(file).Description;
        return (description.Latitude, description.Longitude);
    }

    [Fact]
    public void Read_ManyItemsOfOneLongKey_CopiesTheKeyOnce()
        => AllocatedReading(QuickTime(Box("meta", Keys(new string('k', 50_000)), Box("ilst", [.. Enumerable.Repeat(Item(1, "value"), 2000)]))))
            .Should().BeLessThan(5 * mebibyte);

    [Theory]
    [InlineData("com.apple.quicktime.title")]
    [InlineData("unknown")]
    public void Read_ItemTheWorkerDoesNotUse_IsLeftOut(string key)
        => Read(QuickTime(Box("meta", Keys(key), Box("ilst", Item(1, "value")))))
            .OfType<QuickTimeMetadataHeaderDirectory>().SelectMany(directory => directory.Tags).Should().BeEmpty();

    [Fact]
    public void Read_KeyedLocation_IsThePosition()
        => PositionOf(QuickTime(Box("meta", Handler("mdta"), Keys("com.apple.quicktime.make", LocationKey), Box("ilst", Item(1, "Apple"), Item(2, Place)))))
            .Should().Be((12.5, -45.25));

    [Fact]
    public void Read_LocationInTheUserData_IsThePosition()
        => PositionOf(QuickTime(Box("udta", LocationAt(Place)))).Should().Be((12.5, -45.25));

    [Theory]
    [InlineData(18)]
    [InlineData(500)]
    public void Read_LocationInTheUserData_EndsAtItsLengthOrItsBoxesEnd(ushort length)
        => PositionOf(QuickTime(Box("udta", Box("\u00a9xyz", UInt16(length), new byte[2], Utf8(Place + (length == 18 ? "rest" : ""))), Box("free"))))
            .Should().Be((12.5, -45.25));

    public static TheoryData<string, byte[]> KeyedLocations => new()
    {
        { "with a version", QuickTime(Box("meta", new byte[4], Keys(LocationKey), Box("ilst", Item(1, Place)))) },
        { "in the user data", QuickTime(Box("udta", Box("meta", Handler("mdta"), Keys(LocationKey), Box("ilst", Item(1, Place))))) },
        { "after a key list cut short", QuickTime(Box("meta", Box("keys", new byte[7]), Keys(LocationKey), Box("ilst", Item(1, Place)))) },
        { "after a key too long to be known", QuickTime(Box("meta", Keys(new string('k', 2000), LocationKey), Box("ilst", Item(2, Place)))) },
        { "after a handler cut short", QuickTime(Box("meta", Box("hdlr"), Keys(LocationKey), Box("ilst", Item(1, Place)))) },
        { "after an empty metadata atom", QuickTime(Box("meta"), Box("meta", Keys(LocationKey), Box("ilst", Item(1, Place)))) },
        { "given twice, the last", QuickTime(Box("meta", Keys(LocationKey), Box("ilst", Item(1, "+01.0000+001.0000/"), Item(1, Place)))) },
    };

    [Theory]
    [MemberData(nameof(KeyedLocations))]
    public void Read_KeyedLocationInAnotherShape_IsThePosition(string _, byte[] file) => PositionOf(file).Should().Be((12.5, -45.25));

    public static TheoryData<string, byte[]> ItemLists => new()
    {
        { "in the user data", QuickTime(Box("udta", Box("meta", Handler("mdir"), Box("ilst", Box("\u00a9xyz", Data(Place)))))) },
        { "in the user data, without a handler", QuickTime(Box("udta", Box("meta", new byte[4], Box("ilst", Box("\u00a9xyz", Data(Place)))))) },
        { "in the user data, with another handler", QuickTime(Box("udta", Box("meta", Handler("abcd"), Box("ilst", Box("\u00a9xyz", Data(Place)))))) },
        { "with an at sign", QuickTime(Box("udta", Box("meta", Handler("mdir"), Box("ilst", Box("@xyz", Data(Place)))))) },
        { "in the movie", QuickTime(Box("meta", Handler("mdir"), Box("ilst", Box("\u00a9xyz", Data(Place))))) },
    };

    [Theory]
    [MemberData(nameof(ItemLists))]
    public void Read_ItemListWithALocation_IsThePosition(string _, byte[] file) => PositionOf(file).Should().Be((12.5, -45.25));

    [Fact]
    public void Read_ItemListWithADate_DatesTheVideo()
        => Extracted(QuickTime(Box("udta", Box("meta", Handler("mdir"), Box("ilst", Box("\u00a9day", Data("2026-10-30T19:10:45+13:00")))))))
            .Recorded.Should().Be(new RecordedDate.ClockTime(new LocalDateTime(2026, 10, 30, 19, 10, 45), Offset.FromHours(13)));

    public static TheoryData<string, byte[]> VideosWithAnAppleDateAndAnotherDate
    {
        get
        {
            var apple = Box("meta", Handler("mdta"), Keys(CreationDateKey), Box("ilst", Item(1, "2026-10-30T19:10:45+13:00")));
            static byte[] Listed(string date) => Box("udta", Box("meta", Handler("mdir"), Box("ilst", Box("\u00a9day", Data(date)))));
            var year = Listed("2026");
            var whole = Listed("2001-01-01T00:00:00+01:00");
            return new()
            {
                { "Apple's first", QuickTime(apple, year) },
                { "Apple's last", QuickTime(year, apple) },
                { "Apple's last, after a whole date", QuickTime(whole, apple) },
            };
        }
    }

    [Theory]
    [MemberData(nameof(VideosWithAnAppleDateAndAnotherDate))]
    public void Read_ItemListWithADateBesideApples_IsDatedByApples(string _, byte[] file)
        => Extracted(file).Recorded.Should().Be(new RecordedDate.ClockTime(new LocalDateTime(2026, 10, 30, 19, 10, 45), Offset.FromHours(13)));

    [Theory]
    [InlineData("2026-10-30T19:10:45+13:00", 0)]
    [InlineData("yesterday", 1)]
    public void Read_AppleDate_IsLoggedOnlyWhenItDoesNotParse(string date, int logged)
    {
        var logger = new FakeLogger<MetadataExtractionMiddleware>();
        var file = QuickTime(Box("meta", Handler("mdta"), Keys(CreationDateKey), Box("ilst", Item(1, date))));

        new MetadataExtractionMiddleware(logger).Extract(Read(file), HeifPrimaryItem.None, MediaType.Video);

        logger.Collector.GetSnapshot().Where(record => record.Message == $"Failed to parse Apple date '{date}'.").Should().HaveCount(logged);
    }

    public static TheoryData<string, byte[]> VideosWithADateThatDoesNotParse
    {
        get
        {
            const string good = "2026-10-30T19:10:45+13:00";
            const string bad = "yesterday";
            static byte[] Keyed(params string[] dates) => Box("meta", Handler("mdta"), Keys(CreationDateKey), Box("ilst", [.. dates.Select(date => Item(1, date))]));
            static byte[] Listed(params string[] dates) => Box("udta", Box("meta", Handler("mdir"), Box("ilst", [.. dates.Select(date => Box("\u00a9day", Data(date)))])));
            return new()
            {
                { "Apple's, before a listed one", QuickTime(Keyed(bad), Listed(good)) },
                { "Apple's, after a listed one", QuickTime(Listed(good), Keyed(bad)) },
                { "Apple's second", QuickTime(Keyed(good, bad)) },
                { "Apple's first", QuickTime(Keyed(bad, good)) },
                { "Apple's second, before a listed one", QuickTime(Keyed(good, bad), Listed("2001-01-01T00:00:00+01:00")) },
                { "a listed one, after Apple's", QuickTime(Keyed(good), Listed(bad)) },
                { "a listed one, after another", QuickTime(Listed(good, bad)) },
            };
        }
    }

    [Theory]
    [MemberData(nameof(VideosWithADateThatDoesNotParse))]
    public void Read_DateThatDoesNotParse_LeavesTheOneThatDoes(string _, byte[] file)
        => Extracted(file).Recorded.Should().Be(new RecordedDate.ClockTime(new LocalDateTime(2026, 10, 30, 19, 10, 45), Offset.FromHours(13)));

    [Fact]
    public void Read_ItemListWithALocationAfterApplesDate_IsThePosition()
        => PositionOf(QuickTime(
                Box("meta", Handler("mdta"), Keys(CreationDateKey), Box("ilst", Item(1, "2026-10-30T19:10:45+13:00"))),
                Box("udta", Box("meta", Handler("mdir"), Box("ilst", Box("\u00a9xyz", Data(Place)))))))
            .Should().Be((12.5, -45.25));

    [Fact]
    public void Read_ItemListWithADateAfterAnother_TakesTheLast()
        => Extracted(QuickTime(Box("udta", Box("meta", Handler("mdir"), Box("ilst", Box("\u00a9day", Data("2026")), Box("\u00a9day", Data("2026-10-30T19:10:45+13:00")))))))
            .Recorded.Should().Be(new RecordedDate.ClockTime(new LocalDateTime(2026, 10, 30, 19, 10, 45), Offset.FromHours(13)));

    [Fact]
    public void Read_ItemListWithALocationAfterAnother_TakesTheLast()
        => PositionOf(QuickTime(Box("udta", Box("meta", Handler("mdir"), Box("ilst", Box("\u00a9xyz", Data("+01.0000+001.0000/")), Box("\u00a9xyz", Data(Place)))))))
            .Should().Be((12.5, -45.25));

    public static TheoryData<string, byte[]> VideosWithoutALocation => new()
    {
        { "an item of no key", QuickTime(Box("meta", Keys(LocationKey), Box("ilst", Item(0, Place), Item(2, Place), Item(uint.MaxValue, Place)))) },
        { "an item without data", QuickTime(Box("meta", Keys(LocationKey), Box("ilst", Item(1, Box("name", UInt32(1), new byte[4], Utf8(Place)))))) },
        { "a list named in a keyed movie", QuickTime(Box("meta", Handler("abcd"), Box("ilst", Box("\u00a9xyz", Data(Place))))) },
        { "a list named by keys", QuickTime(Box("udta", Box("meta", Handler("mdta"), Box("ilst", Box("\u00a9xyz", Data(Place)))))) },
        { "metadata outside the movie", [.. QuickTime(), .. Box("udta", LocationAt(Place)), .. Box("free", Box("udta", LocationAt(Place)))] },
    };

    [Theory]
    [MemberData(nameof(VideosWithoutALocation))]
    public void Read_LocationInNoPlaceForOne_IsLeftOut(string _, byte[] file) => PositionOf(file).Should().Be((null, null));

    [Theory]
    [InlineData(1024, true)]
    [InlineData(1025, false)]
    public void Read_ItemTooLongForADateOrALocation_IsLeftOut(int length, bool isRead)
        => Read(QuickTime(Box("meta", Keys(LocationKey), Box("ilst", Item(1, new string('1', length))))))
            .OfType<QuickTimeMetadataHeaderDirectory>().Should().ContainSingle()
            .Which.ContainsTag(QuickTimeMetadataHeaderDirectory.TagGpsLocation).Should().Be(isRead);

    // ==========================================================================
    // Canon's EXIF
    // ==========================================================================

    [Fact]
    public void Read_CanonVideo_HasItsCameraAndPosition()
    {
        var description = Extracted(QuickTime(CanonBox(
            Box("CMT1", Block(Text(Make, "Canon"), Text(Model, "EOS R7"))),
            Box("CMT2", Block(Text(LensModel, "RF-S18-150mm"))),
            Box("CMT4", Block(Text(1, "N"), Rationals(2, 12, 30, 0), Text(3, "W"), Rationals(4, 45, 15, 0)))))).Description;

        (description.CameraMake, description.CameraModel, description.LensModel).Should().Be(("Canon", "EOS R7", "RF-S18-150mm"));
        (description.Latitude, description.Longitude).Should().Be((12.5, -45.25));
    }

    private static string? MakeOf(byte[] file) => Extracted(file).Description.CameraMake;

    [Fact]
    public void Read_CanonBoxesInAnotherMakersBox_AreLeftOut()
        => MakeOf(QuickTime(Box("uuid", new byte[16], Box("CMT1", Block(Text(Make, "Canon")))), Box("uuid"))).Should().BeNull();

    [Fact]
    public void Read_CanonBoxOrFieldGivenAgain_KeepsTheFirst()
        => MakeOf(QuickTime(CanonBox(Box("CMT3"), Box("CMT1", Block(Text(Make, "One"), Text(Make, "Two"))), Box("CMT1", Block(Text(Make, "Three")))))).Should().Be("One");

    [Fact]
    public void Read_CanonBoxThatBreaksOff_KeepsWhatIsBefore()
    {
        var block = Block(Text(Make, "Canon"), Text(Model, "EOS R7"));

        MakeOf(QuickTime(CanonBox(Box("CMT1", block[..^3])), Track(640, 480))).Should().Be("Canon");
        Extracted(QuickTime(CanonBox(Box("CMT1", block[..^3])), Track(640, 480))).Description.Width.Should().Be(640);
    }

    [Fact]
    public void Read_CanonBoxThatPointsAtOtherDirectories_ReadsOnlyItsFirst()
    {
        byte[] followed = [.. "II"u8, 42, 0, 8, 0, 0, 0, 0, 0, 14, 0, 0, 0, .. Block(Short(1, 1))[8..]];

        Read(QuickTime(CanonBox(Box("CMT1", Block(Nested(ExifPointer, Text(Make, "Nested")))), Box("CMT4", followed))))
            .Where(directory => directory.TagCount > 0).Should().ContainSingle().Which.Should().BeOfType<QuickTimeMovieHeaderDirectory>();
    }

    [Fact]
    public void Read_CanonBoxWithEveryEntryOnOneLargeValue_KeepsNoneButTheFields()
    {
        const int entries = 2000;
        byte[] table = [.. "II"u8, 42, 0, 8, 0, 0, 0, .. BitConverter.GetBytes((ushort)entries),
            .. Enumerable.Range(0, entries).SelectMany(index => (byte[])[.. BitConverter.GetBytes((ushort)(40_000 + index)), 1, 0, .. BitConverter.GetBytes(50_000), 0, 1, 0, 0])];

        AllocatedReading(QuickTime(CanonBox(Box("CMT1", table, new byte[100_000])))).Should().BeLessThan(5 * mebibyte);
    }

    [Fact]
    public void Read_ManyBrokenCanonBoxes_OpensTheFirstOfAKind()
        => ThrownExceptions.CountIn<Exception>(() => Read(QuickTime(CanonBox([.. Enumerable.Repeat(Box("CMT1"), 50)])))).Should().Be(1);

    // ==========================================================================
    // AVI
    // ==========================================================================

    private static byte[] Avi(params byte[][] chunks) => WebpParts.Chunk("RIFF", [.. "AVI "u8, .. chunks.SelectMany(chunk => chunk), .. new byte[8]]);

    private static byte[] StreamHeader(string type, uint unitsPerFrame, uint unitsPerSecond, uint frames)
        => [.. Utf8(type + "H264"), .. new byte[12], .. BitConverter.GetBytes(unitsPerFrame), .. BitConverter.GetBytes(unitsPerSecond), .. new byte[4], .. BitConverter.GetBytes(frames)];

    private static int? SecondsOf(params byte[][] streamHeaders)
        => Extracted(Avi([.. streamHeaders.Select(header => WebpParts.Chunk("strh", header))])).Description.DurationInSeconds;

    [Fact]
    public void Read_Avi_GivesWhatTheLibrarysWholeReaderGivesAndItsLength()
    {
        var file = EmbeddedFixtures.Read("exif-clip.avi");
        var library = Extracted(ImageMetadataReader.ReadMetadata(new MemoryStream(file)));

        Extracted(file).Should().Be(library with { Description = library.Description with { DurationInSeconds = 3 } });
    }

    [Fact]
    public void Read_AviWithStreamHeadersCutShort_PassesThemWithoutAnException()
    {
        var header = StreamHeader("vids", 1, 25, 100);
        var file = Avi([.. Enumerable.Repeat(WebpParts.Chunk("strh", header[..^1]), 50), WebpParts.Chunk("strh", header),
            WebpParts.Chunk("IDIT", Utf8("MON SEP 10 20:52:00 2012"))]);

        ThrownExceptions.CountIn<Exception>(() => Read(file)).Should().Be(0);
        Extracted(file).Description.DurationInSeconds.Should().Be(4);
        Extracted(file).Recorded.Should().Be(new RecordedDate.ClockTime(new LocalDateTime(2012, 9, 10, 20, 52, 0), null));
    }

    [Theory]
    [InlineData(1, 25, 135_000, 5400)]
    [InlineData(1001, 30_000, 2_700_000, 90_090)]
    [InlineData(1, 25, 0, 0)]
    [InlineData(1, 0, 100, null)]
    [InlineData(0, 0, 0, null)]
    [InlineData(uint.MaxValue, 1, uint.MaxValue, null)]
    [InlineData(1, 1, int.MaxValue, int.MaxValue)]
    public void Read_Avi_ItsLengthIsItsFramesAtTheirRate(uint unitsPerFrame, uint unitsPerSecond, uint frames, int? seconds)
        => SecondsOf(StreamHeader("vids", unitsPerFrame, unitsPerSecond, frames)).Should().Be(seconds);

    [Fact]
    public void Read_AviWithSound_TakesTheVideosLength()
        => SecondsOf(StreamHeader("vids", 1, 25, 100), StreamHeader("auds", 1, 48_000, 480_000)).Should().Be(4);

    private static byte[] AviOfSize(uint declared, params byte[][] chunks)
    {
        var file = Avi(chunks);
        BitConverter.GetBytes(declared).CopyTo(file, 4);
        return file;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1u << 31)]
    [InlineData(uint.MaxValue)]
    [InlineData(int.MaxValue)]
    public void Read_AviWhoseSizeIsNotItsOwn_IsReadToItsEnd(uint declared)
    {
        var file = AviOfSize(declared, WebpParts.Chunk("strh", StreamHeader("vids", 1, 25, 100)), WebpParts.Chunk("IDIT", Utf8("MON SEP 10 20:52:00 2012")));

        ThrownExceptions.CountIn<Exception>(() => Read(file)).Should().Be(0);
        Extracted(file).Description.DurationInSeconds.Should().Be(4);
        Extracted(file).Recorded.Should().Be(new RecordedDate.ClockTime(new LocalDateTime(2012, 9, 10, 20, 52, 0), null));
    }

    [Fact]
    public void Read_AviWithBytesAfterItsSize_LeavesThemOut()
    {
        var first = WebpParts.Chunk("strh", StreamHeader("vids", 1, 25, 100));

        Extracted(AviOfSize((uint)(4 + first.Length), first, WebpParts.Chunk("strh", StreamHeader("vids", 1, 25, 200)))).Description.DurationInSeconds.Should().Be(4);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3_000_000_000)]
    public void Read_AviOfThreeGigabytes_HasItsLength(uint declared)
    {
        var file = AviOfSize(declared, WebpParts.Chunk("strh", StreamHeader("vids", 1, 25, 100)), WebpParts.Chunk("movi", new byte[8]));

        Extracted(MediaMetadata.Read(new LongStream(file, 3_000_000_000), MediaType.Video)).Description.DurationInSeconds.Should().Be(4);
    }

    /// <summary>A stream that says it is longer than the bytes it holds.</summary>
    /// <param name="bytes">What it holds.</param>
    /// <param name="length">What it says.</param>
    private sealed class LongStream(byte[] bytes, long length) : MemoryStream(bytes)
    {
        public override long Length => length;
    }
}
