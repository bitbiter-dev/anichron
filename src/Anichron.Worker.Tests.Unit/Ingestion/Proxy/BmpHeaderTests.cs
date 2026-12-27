using Anichron.Worker.Ingestion.Proxy;
using static Anichron.Worker.Tests.Unit.Ingestion.IsoBoxes;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class BmpHeaderTests
{
    private const string FileHeader = "424D 00000000 00000000 36000000 ";
    private const string Size = "40000000 40000000 0100 1800 ";

    [Theory]
    [InlineData("28000000", "04000000", true)]
    [InlineData("28000000", "05000000", true)]
    [InlineData("7C000000", "04000000", true)]
    [InlineData("28000000", "00000000", false)]
    [InlineData("28000000", "03000000", false)]
    [InlineData("28000000", "06000000", false)]
    [InlineData("28000000", "04000001", false)]
    [InlineData("0C000000", "04000000", false)]
    [InlineData("27000000", "05000000", false)]
    public void HoldsAnotherPicture_WholeHeader_IsReadFromItsCompression(string headerLength, string compression, bool holds)
        => BmpHeader.HoldsAnotherPicture(Hex(FileHeader + headerLength + Size + compression)).Should().Be(holds);

    [Theory]
    [InlineData("424D")]
    [InlineData(FileHeader + "28000000 " + Size + "040000")]
    public void HoldsAnotherPicture_FileEndingBeforeItsCompression_IsFalse(string hex)
        => BmpHeader.HoldsAnotherPicture(Hex(hex)).Should().BeFalse();
}
