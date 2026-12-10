using Anichron.Testing.Files;

namespace Anichron.Testing.Tests.Unit.Files;

public sealed class RepositoryFileTests
{
    [Fact]
    public void Find_ReturnsTheCommittedFileAboveTheBuildOutput()
    {
        var path = RepositoryFile.Find("docs/schema.sql");

        Assert.Multiple(() =>
        {
            File.ReadAllText(path).Should().Contain("CREATE TABLE");
            AppContext.BaseDirectory.Should().StartWith(Path.GetDirectoryName(Path.GetDirectoryName(path)));
        });
    }

    [Fact]
    public void Find_NoSuchFile_ThrowsNamingThePath()
    {
        var act = () => RepositoryFile.Find("docs/no-such-file.sql");

        act.Should().Throw<FileNotFoundException>().WithMessage($"docs/no-such-file.sql was not found above {AppContext.BaseDirectory}.");
    }
}
