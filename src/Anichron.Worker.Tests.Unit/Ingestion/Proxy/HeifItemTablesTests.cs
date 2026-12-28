using Anichron.Worker.Ingestion.Proxy;
using MetadataExtractor.IO;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class HeifItemTablesTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(15)]
    public void ReadSized_NumberOfAnUnknownSize_IsRefused(int size)
        => FluentActions.Invoking(() => HeifLocationLayout.ReadSized(new SequentialByteArrayReader(new byte[16]), size))
            .Should().Throw<IOException>().WithMessage("A HEIF gives its items' places in numbers of neither 4 nor 8 bytes.");
}
