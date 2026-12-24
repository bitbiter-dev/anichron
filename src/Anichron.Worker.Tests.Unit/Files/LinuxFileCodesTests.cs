using Anichron.Worker.Files;

namespace Anichron.Worker.Tests.Unit.Files;

public sealed class LinuxFileCodesTests
{
    [Theory]
    [InlineData(0x81A4, true)]
    [InlineData(0x8000, true)]
    [InlineData(0x41ED, false)]
    [InlineData(0x11A4, false)]
    [InlineData(0x21B6, false)]
    [InlineData(0x61B0, false)]
    [InlineData(0xA1FF, false)]
    [InlineData(0xC1ED, false)]
    [InlineData(0x01A4, false)]
    public void IsRegularFile_Mode_IsTrueOnlyForTheRegularFileType(int mode, bool regular)
        => LinuxFileCodes.IsRegularFile(mode).Should().Be(regular);

    [Fact]
    public void ErrorOf_NoSuchEntry_IsFileNotFoundNamingThePath()
        => LinuxFileCodes.ErrorOf(2, "/abs/a.jpg", "No such file or directory")
            .Should().BeOfType<FileNotFoundException>()
            .Which.Should().Match<FileNotFoundException>(e => e.FileName == "/abs/a.jpg" && e.Message == "Could not find file '/abs/a.jpg'.");

    [Fact]
    public void ErrorOf_NotADirectory_IsDirectoryNotFound()
        => LinuxFileCodes.ErrorOf(20, "/abs/a.jpg/b.jpg", "Not a directory")
            .Should().BeOfType<DirectoryNotFoundException>()
            .Which.Message.Should().Be("Could not find a part of the path '/abs/a.jpg/b.jpg'.");

    [Theory]
    [InlineData(1)]
    [InlineData(13)]
    public void ErrorOf_NotPermitted_IsUnauthorizedAccess(int error)
        => LinuxFileCodes.ErrorOf(error, "/abs/a.jpg", "Permission denied")
            .Should().BeOfType<UnauthorizedAccessException>()
            .Which.Message.Should().Be("Access to the path '/abs/a.jpg' is denied.");

    [Fact]
    public void ErrorOf_AnyOtherError_IsAnIOExceptionWithItsCodeAndText()
        => LinuxFileCodes.ErrorOf(5, "/abs/a.jpg", "Input/output error")
            .Should().BeOfType<IOException>()
            .Which.Should().Match<IOException>(e => e.HResult == 5 && e.Message == "Input/output error: '/abs/a.jpg'");

    [Theory]
    [InlineData(28, true)]
    [InlineData(122, true)]
    [InlineData(27, false)]
    [InlineData(29, false)]
    [InlineData(121, false)]
    [InlineData(123, false)]
    [InlineData(13, false)]
    public void IsOutOfSpace_Error_IsTrueOnlyForNoSpaceAndQuota(int error, bool outOfSpace)
        => LinuxFileCodes.IsOutOfSpace(error).Should().Be(outOfSpace);
}
