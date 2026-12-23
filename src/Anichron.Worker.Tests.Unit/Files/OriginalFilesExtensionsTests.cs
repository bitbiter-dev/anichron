using Anichron.Worker.Files;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Files;

public sealed class OriginalFilesExtensionsTests
{
    private readonly MockFileSystem fileSystem = new(new Dictionary<string, MockFileData>
    {
        ["/data/originals/mira/a.jpg"] = new([1]),
    });

    private FakeOriginalFiles Originals => field ??= new(fileSystem);

    [Fact]
    public void Exists_FileThatOpens_IsTrueAndLeavesNothingHeld()
    {
        Originals.Exists("/data/originals/mira", "a.jpg").Should().BeTrue();
        Originals.HeldCount.Should().Be(0);
    }

    [Fact]
    public void Exists_RefusedFile_IsFalse()
    {
        Originals.Refuse("/data/originals/mira/a.jpg");

        Originals.Exists("/data/originals/mira", "a.jpg").Should().BeFalse();
    }

    [Theory]
    [InlineData("b.jpg")]
    [InlineData("gone/b.jpg")]
    public void Exists_MissingFileOrFolder_IsFalse(string relativePath)
    {
        Originals.Throw($"/data/originals/mira/{relativePath}", relativePath.Contains('/')
            ? new DirectoryNotFoundException(relativePath)
            : new FileNotFoundException(relativePath));

        Originals.Exists("/data/originals/mira", relativePath).Should().BeFalse();
    }

    [Fact]
    public void Exists_UnreadableFile_Throws()
    {
        Originals.Throw("/data/originals/mira/a.jpg", new UnauthorizedAccessException("denied"));

        var act = () => Originals.Exists("/data/originals/mira", "a.jpg");

        act.Should().Throw<UnauthorizedAccessException>();
    }

    [Fact]
    public void OpenOrRefuse_FileThatOpens_ReturnsIt()
    {
        using var file = Originals.OpenOrRefuse("/data/originals/mira", "a.jpg");

        file.Length.Should().Be(1);
    }

    [Fact]
    public void OpenOrRefuse_RefusedFile_ThrowsNamingItsPath()
    {
        Originals.Refuse("/data/originals/mira/a.jpg");

        var act = () => Originals.OpenOrRefuse("/data/originals/mira", "a.jpg");

        act.Should().Throw<RefusedOriginalException>().WithMessage("a.jpg is not the file at its path under the storage root.");
    }
}
