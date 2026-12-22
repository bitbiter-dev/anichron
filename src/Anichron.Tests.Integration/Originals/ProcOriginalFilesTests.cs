using Anichron.Worker.Files;
using Anichron.Worker.Ingestion.Proxy;

namespace Anichron.Tests.Integration.Originals;

public sealed class ProcOriginalFilesTests : IDisposable
{
    private readonly Libraries libraries = new();
    private readonly ProcOriginalFiles originals = new();

    public void Dispose() => libraries.Dispose();

    private static byte[] ReadAll(OriginalFile file)
    {
        using var stream = file.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    [LinuxFact]
    public void Open_FileAtItsPath_IsHeldWithItsBytesSizeAndModifiedTime()
    {
        var path = Libraries.Write(libraries.Mira, "2024/a.jpg", Libraries.MirasBytes);
        File.SetLastWriteTimeUtc(path, new DateTime(2024, 3, 5, 6, 7, 8, DateTimeKind.Utc));

        using var file = originals.Open(libraries.Mira, "2024/a.jpg");

        file.Should().NotBeNull();
        ReadAll(file).Should().Equal(Libraries.MirasBytes);
        (file.Length, file.LastWriteTimeUtc).Should().Be((Libraries.MirasBytes.Length, new DateTime(2024, 3, 5, 6, 7, 8, DateTimeKind.Utc)));
    }

    [LinuxFact]
    public void Open_LinkToAnotherUsersFile_IsRefused()
    {
        var alices = Libraries.Write(libraries.Alice, "a.jpg", Libraries.AlicesBytes);
        File.CreateSymbolicLink(Path.Combine(libraries.Mira, "a.jpg"), alices);

        originals.Open(libraries.Mira, "a.jpg").Should().BeNull();
    }

    [LinuxFact]
    public void Open_LinkToAFileInTheSameRoot_IsRefused()
    {
        var real = Libraries.Write(libraries.Mira, "real.jpg", Libraries.MirasBytes);
        File.CreateSymbolicLink(Path.Combine(libraries.Mira, "again.jpg"), real);

        originals.Open(libraries.Mira, "again.jpg").Should().BeNull();
    }

    [LinuxFact]
    public void Open_FileUnderAFolderLink_IsRefused()
    {
        Libraries.Write(libraries.Alice, "2024/a.jpg", Libraries.AlicesBytes);
        Directory.CreateSymbolicLink(Path.Combine(libraries.Mira, "2024"), Path.Combine(libraries.Alice, "2024"));

        originals.Open(libraries.Mira, "2024/a.jpg").Should().BeNull();
    }

    [LinuxFact]
    public void Open_RootThatIsALink_IsRefused()
    {
        Libraries.Write(libraries.Alice, "a.jpg", Libraries.AlicesBytes);
        var linkedRoot = Path.Combine(libraries.Originals, "linked");
        Directory.CreateSymbolicLink(linkedRoot, libraries.Alice);

        originals.Open(linkedRoot, "a.jpg").Should().BeNull();
    }

    [LinuxFact]
    public void Open_PathThatLeavesTheRoot_IsRefused()
    {
        Libraries.Write(libraries.Alice, "a.jpg", Libraries.AlicesBytes);

        originals.Open(libraries.Mira, "../alice/a.jpg").Should().BeNull();
    }

    [LinuxFact]
    public void Open_MissingFile_Throws()
    {
        var act = () => originals.Open(libraries.Mira, "gone.jpg");

        act.Should().Throw<FileNotFoundException>();
    }

    [LinuxFact]
    public void Open_Folder_Throws()
    {
        Directory.CreateDirectory(Path.Combine(libraries.Mira, "folder.jpg"));

        var act = () => originals.Open(libraries.Mira, "folder.jpg");

        act.Should().Throw<UnauthorizedAccessException>();
    }

    [LinuxFact]
    public async Task HeldFile_SwappedForALinkAfterTheOpen_IsStillReadByTheWorkerAndByAnotherProcessAsync()
    {
        var path = Libraries.Write(libraries.Mira, "a.jpg", Libraries.MirasBytes);
        var alices = Libraries.Write(libraries.Alice, "a.jpg", Libraries.AlicesBytes);
        using var file = originals.Open(libraries.Mira, "a.jpg");

        Libraries.SwapForLink(path, alices);
        var read = await new SystemProcessLauncher().RunAsync("cat", [file!.ProcessPath], TestContext.Current.CancellationToken);

        ReadAll(file).Should().Equal(Libraries.MirasBytes);
        read.StandardOutput.Should().Equal(Libraries.MirasBytes);
        file.Length.Should().Be(Libraries.MirasBytes.Length);
        (await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)).Should().Equal(Libraries.AlicesBytes);
    }
}
