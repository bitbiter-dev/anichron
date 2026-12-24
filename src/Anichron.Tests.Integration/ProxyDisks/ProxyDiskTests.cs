using Anichron.Tests.Integration.Originals;
using Anichron.Worker.Ingestion.Proxy;
using System.IO.Abstractions;

namespace Anichron.Tests.Integration.ProxyDisks;

public sealed class ProxyDiskTests : IDisposable
{
    private const string Tmpfs = "/dev/shm";

    private readonly string folder = $"{Tmpfs}/anichron-{Guid.NewGuid():N}/nested";

    public void Dispose()
    {
        var parent = Path.GetDirectoryName(folder)!;
        if (Directory.Exists(parent))
            Directory.Delete(parent, recursive: true);
    }

    [LinuxFact]
    public void DriveInfo_FolderThatIsNoMountPoint_ReportsTheFileSystemThatHoldsIt()
    {
        Directory.CreateDirectory(folder);
        var drives = new FileSystem().DriveInfo;

        var size = drives.New(folder).TotalSize;

        size.Should().Be(drives.New(Tmpfs).TotalSize).And.NotBe(drives.New("/").TotalSize);
    }

    [LinuxFact]
    public void Write_ToAFullDevice_FailsWithAnErrorRecognisedAsNoSpace()
    {
        var write = () => File.WriteAllBytes("/dev/full", [1]);

        write.Should().Throw<IOException>().Which.Should().Match<IOException>(e => NoSpace.Is(e));
    }
}
