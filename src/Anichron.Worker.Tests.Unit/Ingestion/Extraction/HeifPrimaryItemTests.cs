using Anichron.Worker.Ingestion.Extraction;
using System.Text;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;

namespace Anichron.Worker.Tests.Unit.Ingestion.Extraction;

public sealed class HeifPrimaryItemTests
{
    private static byte[] Irot(byte angle) => Box("irot", [angle]);

    private static byte[] Clap(params long[] fields) => Box("clap", [.. fields.Select(field => UInt32(unchecked((uint)field)))]);
    private static byte[] Imir(byte axis) => Box("imir", [axis]);
    private static byte[] Ipco(params byte[][] properties) => Box("ipco", properties);
    private static byte[] Pitm(int item) => FullBox("pitm", 0, 0, UInt16(item));

    // hvcC and ispe stand in front, as in a real file, so the transforms sit at indexes 3 and up.
    private static byte[] Properties(params byte[][] transforms)
        => Ipco([Box("hvcC", new byte[23]), FullBox("ispe", 0, 0, UInt32(64), UInt32(32)), .. transforms]);

    private static byte[] Entry(int item, params byte[] indexes) => [.. UInt16(item), (byte)indexes.Length, .. indexes];

    private static byte[] Ipma(params byte[][] entries) => FullBox("ipma", 0, 0, [UInt32((uint)entries.Length), .. entries]);

    private static byte[] Heif(params byte[][] metaChildren)
        => [.. Box("ftyp", Encoding.ASCII.GetBytes("heic"), new byte[4], Encoding.ASCII.GetBytes("mif1heic")),
            .. FullBox("meta", 0, 0, [FullBox("hdlr", 0, 0, new byte[4], Encoding.ASCII.GetBytes("pict"), new byte[13]), .. metaChildren])];

    private static IReadOnlyList<int> Read(byte[] file)
        => [.. HeifPrimaryItem.Read(new MemoryStream(file)).Transforms.Select(transform => transform.Should().BeOfType<HeifOrientation>().Subject.Orientation)];

    [Fact]
    public void Read_RotationThenMirror_IsBothInThatOrder()
        => Read(Heif(Pitm(1), Box("iprp", Properties(Irot(1), Imir(0)), Ipma(Entry(1, 0x81, 0x82, 0x83, 0x84))))).Should().Equal(8, 4);

    [Fact]
    public void Read_MirrorListedBeforeRotation_IsBothInTheListedOrder()
        => Read(Heif(Pitm(1), Box("iprp", Properties(Irot(1), Imir(0)), Ipma(Entry(1, 0x81, 0x82, 0x84, 0x83))))).Should().Equal(4, 8);

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 8)]
    [InlineData(2, 3)]
    [InlineData(3, 6)]
    [InlineData(0xFD, 8)]
    public void Read_Rotation_IsItsAnticlockwiseQuarterTurnsAsAnOrientation(byte angle, int orientation)
        => Read(Heif(Pitm(1), Box("iprp", Properties(Irot(angle)), Ipma(Entry(1, 0x83))))).Should().Equal(orientation);

    [Theory]
    [InlineData(0, 4)]
    [InlineData(1, 2)]
    [InlineData(0xFE, 4)]
    [InlineData(0xFF, 2)]
    public void Read_Mirror_FlipsTopBottomOnAxis0AndLeftRightOnAxis1(byte axis, int orientation)
        => Read(Heif(Pitm(1), Box("iprp", Properties(Imir(axis)), Ipma(Entry(1, 0x83))))).Should().Equal(orientation);

    [Fact]
    public void Read_NonEssentialAssociation_StillCounts()
        => Read(Heif(Pitm(1), Box("iprp", Properties(Irot(1)), Ipma(Entry(1, 0x03))))).Should().Equal(8);

    [Fact]
    public void Read_TransformsOfAnotherItem_AreNotThePrimarys()
        => Read(Heif(Pitm(2), Box("iprp", Properties(Irot(3), Irot(1)), Ipma(Entry(1, 0x83), Entry(2, 0x84))))).Should().Equal(8);

    [Fact]
    public void Read_PrimaryItemAfterTheProperties_IsStillFound()
        => Read(Heif(Box("iprp", Properties(Irot(3), Irot(1)), Ipma(Entry(1, 0x83), Entry(2, 0x84))), Pitm(2))).Should().Equal(8);

    [Fact]
    public void Read_AssociationsBeforeTheirProperties_AreStillResolved()
        => Read(Heif(Pitm(1), Box("iprp", Ipma(Entry(1, 0x83)), Properties(Irot(1))))).Should().Equal(8);

    [Fact]
    public void Read_ThirtyTwoBitItemIds_FindThePrimary()
        => Read(Heif(
                FullBox("pitm", 1, 0, UInt32(70_000)),
                Box("iprp", Properties(Irot(3), Irot(1)),
                    FullBox("ipma", 1, 0, UInt32(2), UInt32(1), [1, 0x83], UInt32(70_000), [1, 0x84]))))
            .Should().Equal(8);

    [Fact]
    public void Read_SixteenBitPropertyIndexes_DropTheEssentialBit()
        => Read(Heif(Pitm(1), Box("iprp", Properties(Irot(1), Imir(1)),
                FullBox("ipma", 0, 1, UInt32(1), UInt16(1), [2], UInt16(0x8003), UInt16(0x0004)))))
            .Should().Equal(8, 2);

    [Fact]
    public void Read_PropertiesThatAreNotTransforms_AreSkipped()
        => Read(Heif(Pitm(1), Box("iprp", Properties(Irot(1)), Ipma(Entry(1, 0x81, 0x82, 0x83))))).Should().Equal(8);

    [Fact]
    public void Read_TransformAsTheFirstProperty_Counts()
        => Read(Heif(Pitm(1), Box("iprp", Ipco(Irot(1)), Ipma(Entry(1, 0x81))))).Should().Equal(8);

    [Fact]
    public void Read_IndexZeroAndIndexesPastTheProperties_AreSkipped()
        => Read(Heif(Pitm(1), Box("iprp", Properties(Irot(1)), Ipma(Entry(1, 0x80, 0x84, 0x83, 0x7F))))).Should().Equal(8);

    public static TheoryData<string, byte[]> FilesWithoutPrimaryTransforms => new()
    {
        { "no pitm", Heif(Box("iprp", Properties(Irot(1)), Ipma(Entry(1, 0x83)))) },
        { "a primary with no associations", Heif(Pitm(2), Box("iprp", Properties(Irot(1)), Ipma(Entry(1, 0x83)))) },
        { "a primary with no transforms", Heif(Pitm(1), Box("iprp", Properties(), Ipma(Entry(1, 0x81, 0x82)))) },
        { "no ipco", Heif(Pitm(1), Box("iprp", Ipma(Entry(1, 0x83)))) },
        { "properties outside iprp", Heif(Pitm(1), Properties(Irot(1)), Box("iprp", Ipma(Entry(1, 0x83)))) },
        { "properties in another iprp child", Heif(Pitm(1), Box("iprp", Box("free", Properties(Irot(1))), Ipma(Entry(1, 0x83)))) },
        { "associations outside iprp", Heif(Pitm(1), Box("iprp", Properties(Irot(1))), Ipma(Entry(1, 0x83))) },
        { "no meta", [.. Box("ftyp", Encoding.ASCII.GetBytes("heic")), .. FullBox("moov", 0, 0, Pitm(1), Box("iprp", Properties(Irot(1)), Ipma(Entry(1, 0x83))))] },
        { "an empty file", [] },
    };

    private static HeifSize? CodedSize(byte[] file) => HeifPrimaryItem.Read(new MemoryStream(file)).CodedSize;

    [Fact]
    public void Read_SizeOfThePrimaryItem_IsItsCodedSize()
        => CodedSize(Heif(Pitm(1), Box("iprp", Properties(Irot(1)), Ipma(Entry(1, 0x81, 0x82, 0x83))))).Should().Be(new HeifSize(64, 32));

    [Fact]
    public void Read_SeveralSizesOnThePrimaryItem_TakesTheLast()
        => CodedSize(Heif(Pitm(1), Box("iprp", Properties(FullBox("ispe", 0, 0, UInt32(8), UInt32(6))), Ipma(Entry(1, 0x82, 0x83)))))
            .Should().Be(new HeifSize(8, 6));

    [Fact]
    public void Read_PrimaryItemNamedAfterItsProperties_IsRead()
        => CodedSize(Heif(Box("iprp", Properties(Irot(1)), Ipma(Entry(1, 0x82))), Pitm(1))).Should().Be(new HeifSize(64, 32));

    [Fact]
    public void Read_PropertiesOfAnItemGivenAgain_AreTheLastOnes()
        => CodedSize(Heif(Pitm(1), Box("iprp", Properties(Irot(1)), Ipma(Entry(1, 0x82), Entry(2, 0x82), Entry(1, 0x83))))).Should().BeNull();

    [Fact]
    public void Read_EntryPastTheDeclaredCount_IsLeftOut()
        => CodedSize(Heif(Pitm(1), Box("iprp", Properties(Irot(1)), FullBox("ipma", 0, 0, UInt32(1), Entry(1, 0x82), Entry(1, 0x83)))))
            .Should().Be(new HeifSize(64, 32));

    [Fact]
    public void Read_SizeOfAnotherItem_IsNotThePrimarys()
        => CodedSize(Heif(Pitm(2), Box("iprp", Properties(Irot(1)), Ipma(Entry(1, 0x82), Entry(2, 0x83))))).Should().BeNull();

    [Theory]
    [MemberData(nameof(FilesWithoutPrimaryTransforms))]
    public void Read_FileWithoutTransformsOnItsPrimaryItem_IsNone(string _, byte[] file)
        => Read(file).Should().BeEmpty();

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(9)]
    [InlineData(20)]
    public void Read_TruncatedFile_FindsNothing(int cut)
        => Read(Heif(Pitm(1), Box("iprp", Properties(Irot(1)), Ipma(Entry(1, 0x83))))[..^cut]).Should().BeEmpty();

    // ==========================================================================
    // clap
    // ==========================================================================

    private static HeifFraction F(long numerator, long denominator) => HeifFraction.Parse(numerator, denominator)!.Value;

    private static HeifCleanAperture Aperture(long width, long height, long horizontalOffset, long verticalOffset, long offsetDenominator = 1)
        => new(F(width, 1), F(height, 1), F(horizontalOffset, offsetDenominator), F(verticalOffset, offsetDenominator));

    private static IReadOnlyList<IHeifTransform> Transforms(byte[] file) => HeifPrimaryItem.Read(new MemoryStream(file)).Transforms;

    [Fact]
    public void Read_CleanAperture_IsItsFourFractions()
        => Transforms(Heif(Pitm(1), Box("iprp", Properties(Clap(8, 1, 10, 1, 3, 2, -11, 2)), Ipma(Entry(1, 0x83)))))
            .Should().Equal(new HeifCleanAperture(F(8, 1), F(10, 1), F(3, 2), F(-11, 2)));

    [Fact]
    public void Read_CleanApertureAmongTheOtherTransforms_KeepsTheListedOrder()
        => Transforms(Heif(Pitm(1), Box("iprp", Properties(Imir(1), Clap(8, 1, 10, 1, 2, 1, -6, 1), Irot(1)), Ipma(Entry(1, 0x85, 0x84, 0x83)))))
            .Should().Equal(new HeifOrientation(8), Aperture(8, 10, 2, -6), new HeifOrientation(2));

    [Theory]
    [InlineData(8, 0, 10, 1, 0, 1, 0, 1)]
    [InlineData(8, 1, 10, 0, 0, 1, 0, 1)]
    [InlineData(8, 1, 10, 1, 0, 0, 0, 1)]
    [InlineData(8, 1, 10, 1, 0, 1, 0, 0)]
    [InlineData(2_147_483_648, 1, 10, 1, 0, 1, 0, 1)]
    [InlineData(8, 1, 2_147_483_648, 1, 0, 1, 0, 1)]
    [InlineData(8, 1, 10, 1, 0, 2_147_483_648, 0, 1)]
    [InlineData(8, 1, 10, 1, 0, 1, 0, 2_147_483_648)]
    public void Read_CleanApertureLibheifRejects_IsSkipped(long w, long wd, long h, long hd, long x, long xd, long y, long yd)
        => Transforms(Heif(Pitm(1), Box("iprp", Properties(Irot(1), Clap(w, wd, h, hd, x, xd, y, yd)), Ipma(Entry(1, 0x83, 0x84)))))
            .Should().Equal(new HeifOrientation(8));

    // Expected sizes are libheif's Box_clap::get_crop and the clamp after it, worked by hand on a 12x34 image.
    [Theory]
    [InlineData("centred off-centre", 8, 10, 2, -6, 1, 8, 10)]
    [InlineData("odd offsets", 8, 10, 3, -11, 2, 8, 10)]
    [InlineData("past the top and right", 8, 10, 4, -15, 1, 6, 8)]
    [InlineData("past the right, left rounded down", 8, 10, 9, 0, 2, 6, 10)]
    [InlineData("past the bottom, top rounded half up", 8, 10, 0, 33, 2, 8, 5)]
    [InlineData("one column wide at the left edge", 2, 10, -6, 0, 1, 1, 10)]
    [InlineData("ending one past the right edge", 8, 10, 3, 0, 1, 7, 10)]
    [InlineData("wholly left of the image", 2, 10, -20, 0, 1, 12, 10)]
    [InlineData("wholly right of the image", 8, 10, 20, 0, 1, 12, 34)]
    [InlineData("wholly below the image", 8, 10, 0, 40, 1, 12, 34)]
    public void StoredSize_CleanAperture_IsTheSizeLibheifCropsTo(
        string _, long apertureWidth, long apertureHeight, long horizontalOffset, long verticalOffset, long offsetDenominator, int width, int height)
        => new HeifPrimaryItem([Aperture(apertureWidth, apertureHeight, horizontalOffset, verticalOffset, offsetDenominator)])
            .StoredSize(12, 34).Should().Be((width, height));

    [Fact]
    public void StoredSize_NoTransforms_IsTheCodedSize()
        => HeifPrimaryItem.None.StoredSize(12, 34).Should().Be((12, 34));

    [Fact]
    public void StoredSize_QuarterTurn_IsTheCodedSizeAsStored()
        => new HeifPrimaryItem([new HeifOrientation(8)]).StoredSize(12, 34).Should().Be((12, 34));

    [Fact]
    public void StoredSize_CropThenQuarterTurn_IsTheCropAsStored()
        => new HeifPrimaryItem([Aperture(8, 10, 2, -6), new HeifOrientation(8), new HeifOrientation(2)]).StoredSize(12, 34).Should().Be((8, 10));

    [Fact]
    public void StoredSize_QuarterTurnThenCrop_CropsTheTurnedImage()
        => new HeifPrimaryItem([new HeifOrientation(8), Aperture(8, 10, 2, -6)]).StoredSize(12, 34).Should().Be((6, 8));

    [Fact]
    public void StoredSize_HalfTurnThenCrop_CropsWithoutSwapping()
        => new HeifPrimaryItem([new HeifOrientation(3), Aperture(8, 10, 2, -6)]).StoredSize(12, 34).Should().Be((8, 10));

    [Fact]
    public void Orientation_ComposesTheRotationsAndMirrorsAndIgnoresTheCrop()
        => new HeifPrimaryItem([new HeifOrientation(8), Aperture(8, 10, 2, -6), new HeifOrientation(4)]).Orientation.Should().Be(5);

    [Fact]
    public void Orientation_NoTransforms_IsUpright()
        => HeifPrimaryItem.None.Orientation.Should().Be(1);
}
