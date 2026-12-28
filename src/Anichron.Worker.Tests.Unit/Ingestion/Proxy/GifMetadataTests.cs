using Anichron.Worker.Ingestion.Proxy;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class GifMetadataTests
{
    private const string Header = "474946383961 0100 0100 80 00 00 000000 FFFFFF ";
    private const string Control = "21F9 04 00000000 00 ";
    private const string Picture = "2C 0000 0000 0100 0100 00 02 02 4401 00 ";
    private const string Comment = "21FE 02 4142 01 43 00 ";
    private const string PlainText = "2101 01 41 00 ";
    private const string Loop = "21FF 0B 4E45545343415045322E30 03 010000 00 ";
    private const string Resources = "21FF 0B 4D474B3842494D30303030 02 4142 00 ";
    private const string Profile = "21FF 0B 4943435247424731303132 02 4142 00 ";
    private const string Gamma = "21FF 0B 496D6167654D616769636B 02 4142 00 ";

    private static string Strip(string gif)
    {
        var stripped = GifMetadata.Strip(Hex(gif));
        stripped.Orientation.Should().BeNull();
        return Convert.ToHexString(stripped.File);
    }

    private static string Expected(string gif) => Convert.ToHexString(Hex(gif));

    [Fact]
    public void Strip_ExtensionsBeforeThePicture_KeepsWhatItsLookNeeds()
        => Strip(Header + Comment + Control + PlainText + Profile + Loop + Gamma + Resources + Picture + "3B")
            .Should().Be(Expected(Header + Control + Profile + Gamma + Picture + "3B"));

    [Fact]
    public void Strip_SeveralColourProfiles_KeepsOnlyTheLastBeforeThePicture()
    {
        const string last = "21FF 0B 4943435247424731303132 03 414243 00 ";

        Strip(Header + Profile + Comment + Profile + Control + last + Loop + Picture + Profile + "3B")
            .Should().Be(Expected(Header + Control + last + Picture + Profile + "3B"));
    }

    [Fact]
    public void Strip_ManyColourProfiles_KeepsOneInTheFile()
        => Strip(Header + string.Concat(Enumerable.Repeat(Profile, 1000)) + Picture + "3B").Should().Be(Expected(Header + Profile + Picture + "3B"));

    [Fact]
    public void Strip_NoColourTable_FindsTheExtensions()
        => Strip("474946383961 0100 0100 07 00 00 " + Comment + Picture + "3B").Should().Be(Expected("474946383961 0100 0100 07 00 00 " + Picture + "3B"));

    [Fact]
    public void Strip_LargerColourTable_IsSkippedWhole()
    {
        const string header = "474946383961 0100 0100 81 00 00 21FE01410021FE0141000000 ";

        Strip(header + Comment + Picture + "3B").Should().Be(Expected(header + Picture + "3B"));
    }

    [Fact]
    public void Strip_WhatIsAfterThePicture_IsKept()
    {
        var gif = Hex(Header + Control + Picture + Comment + "3B");

        GifMetadata.Strip(gif).File.Should().BeSameAs(gif);
    }

    [Theory]
    [InlineData("21FF 02 4943 0B 4943435247424731303132 00 ")]
    [InlineData("21FF 0C 4943435247424731303132FF 00 ")]
    [InlineData("21FE 0B 49434352474247313031 32 00 ")]
    public void Strip_ExtensionThatIsNoColourProfile_IsDropped(string extension)
        => Strip(Header + extension + Picture + "3B").Should().Be(Expected(Header + Picture + "3B"));

    [Fact]
    public void Strip_BytesOfNoBlock_AreSkippedOneByOne()
        => Strip(Header + "00 41 " + Comment + "00 " + Picture + "3B").Should().Be(Expected(Header + "00 41 00 " + Picture + "3B"));

    [Theory]
    [InlineData("21FE 05 4142")]
    [InlineData("21FE 02 4142")]
    [InlineData("21FE")]
    [InlineData("21")]
    public void Strip_ExtensionTheFileEndsIn_IsDropped(string cut)
        => Strip(Header + cut).Should().Be(Expected(Header));

    [Theory]
    [InlineData("474946383961")]
    [InlineData("474946383961 0100 0100")]
    [InlineData("474946383961 0100 0100 80 00 00 0000")]
    public void Strip_FileThatEndsInItsHeader_IsTheFileItself(string hex)
    {
        var gif = Hex(hex);

        GifMetadata.Strip(gif).File.Should().BeSameAs(gif);
    }
}
