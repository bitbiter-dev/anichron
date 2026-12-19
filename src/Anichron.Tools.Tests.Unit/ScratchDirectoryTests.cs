namespace Anichron.Tools.Tests.Unit;

public sealed class ScratchDirectoryTests : IDisposable
{
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("scratch-directory-");

    public void Dispose() => root.Delete(recursive: true);

    [Fact]
    public void AScratchDirectory_IsGoneWithWhatItHeldOnceDisposed()
    {
        var scratch = new ScratchDirectory();
        Directory.CreateDirectory(Path.Combine(scratch.Path, "inner"));
        File.WriteAllText(Path.Combine(scratch.Path, "inner", "file"), "held");

        scratch.Dispose();

        Directory.Exists(scratch.Path).Should().BeFalse();
    }

    [Fact]
    public void ByDefault_ItIsANewToolsDirectoryUnderTheTemporaryDirectory()
    {
        using var scratch = new ScratchDirectory();

        Directory.Exists(scratch.Path).Should().BeTrue();
        Path.GetDirectoryName(scratch.Path).Should().Be(Path.GetFullPath(Path.GetTempPath()).TrimEnd('/'));
        Path.GetFileName(scratch.Path).Should().StartWith("anichron-tools.");
    }

    [Theory]
    [InlineData("tmp//x")]
    [InlineData("tmp//x/")]
    [InlineData("tmp/x/")]
    public void ARootWithADoubledOrTrailingSlash_GivesANormalisedPath(string under)
    {
        using var scratch = new ScratchDirectory($"{root.FullName}/{under}", "run.");

        Path.GetDirectoryName(scratch.Path).Should().Be($"{Path.GetFullPath(root.FullName)}/tmp/x");
        Path.GetFileName(scratch.Path).Should().StartWith("run.").And.HaveLength("run.".Length + Path.GetRandomFileName().Length);
        scratch.Path.Should().NotContain("//");
        Directory.Exists(scratch.Path).Should().BeTrue();
    }

    [Fact]
    public void TwoScratchDirectories_AreTwoDirectories()
    {
        using var first = new ScratchDirectory(root.FullName, "run.");
        using var second = new ScratchDirectory(root.FullName, "run.");

        first.Path.Should().NotBe(second.Path);
    }
}
