using Anichron.Core;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Startup;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Startup;

public sealed class ProxyRootCheckTests
{
    private const string Remedy = " The folder mounted at /data/proxies and everything in it must belong to the Worker's user, uid 1654: "
        + "run `chown -R 1654:1654` on it on the host (docs/self-hosting.md, \"Storage\").";

    [Fact]
    public async Task StartAsync_AWritableProxyRoot_StartsAndLeavesNothingBehindAsync()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.Directory.CreateDirectory(StoragePath.ProxiesRoot);
        fileSystem.AddFile($"{StoragePath.ProxiesRoot}/kept", new MockFileData("a proxy"));

        await Check(fileSystem).StartAsync(TestContext.Current.CancellationToken);

        fileSystem.Directory.EnumerateFileSystemEntries(StoragePath.ProxiesRoot, "*", SearchOption.AllDirectories)
            .Should().Equal($"{StoragePath.ProxiesRoot}/kept");
    }

    [Fact]
    public async Task StartAsync_AWritableProxyRoot_WritesAFileThereAsync()
    {
        var fileSystem = WritableFileSystem();

        await Check(fileSystem).StartAsync(TestContext.Current.CancellationToken);

        fileSystem.File.Received(1).Create(Arg.Is<string>(p => p.StartsWith(StoragePath.ProxiesRoot + "/", StringComparison.Ordinal)));
        fileSystem.File.Received(1).Delete(Arg.Is<string>(p => p.StartsWith(StoragePath.ProxiesRoot + "/", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task StartAsync_TheProxyRootDeniesTheWrite_StopsTheStartNamingTheFolderAndTheChownAsync()
    {
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.File.Create(Arg.Any<string>()).Returns(_ => throw new UnauthorizedAccessException("Access to the path is denied."));

        var start = () => Check(fileSystem).StartAsync(TestContext.Current.CancellationToken);

        (await start.Should().ThrowAsync<InvalidOperationException>()).WithMessage(
            "The Worker cannot write to /data/proxies: Access to the path is denied." + Remedy);
    }

    [Fact]
    public async Task StartAsync_AHashFolderDeniesTheWrite_StopsTheStartNamingItAsync()
    {
        var fileSystem = FileSystemDenying("3f");

        var start = () => Check(fileSystem).StartAsync(TestContext.Current.CancellationToken);

        (await start.Should().ThrowAsync<InvalidOperationException>()).WithMessage(
            "The Worker cannot write to /data/proxies/3f: Access to the path is denied." + Remedy);
    }

    [Fact]
    public async Task StartAsync_AFolderThatIsNoHashFolderDeniesTheWrite_StartsAsync()
    {
        var fileSystem = FileSystemDenying("lost+found");

        var start = () => Check(fileSystem).StartAsync(TestContext.Current.CancellationToken);

        await start.Should().NotThrowAsync();
    }

    [Fact]
    public async Task StartAsync_TheProxyRootIsMissing_StopsTheStartAsync()
    {
        var start = () => Check(new MockFileSystem()).StartAsync(TestContext.Current.CancellationToken);

        (await start.Should().ThrowAsync<InvalidOperationException>())
            .WithMessage("The Worker cannot write to /data/proxies: *" + Remedy)
            .WithInnerException<DirectoryNotFoundException>();
    }

    [Fact]
    public async Task StartAsync_TheDeleteFails_StopsTheStartAsync()
    {
        var fileSystem = WritableFileSystem();
        fileSystem.File.When(f => f.Delete(Arg.Any<string>())).Do(_ => throw new IOException("Read-only file system"));

        var start = () => Check(fileSystem).StartAsync(TestContext.Current.CancellationToken);

        await start.Should().ThrowAsync<InvalidOperationException>().WithMessage("*Read-only file system*");
    }

    private static ProxyRootCheck Check(IFileSystem fileSystem) => new(fileSystem, new TwoLevelHexShardStrategy());

    private static IFileSystem FileSystemDenying(string folder)
    {
        var folders = new MockFileSystem();
        folders.Directory.CreateDirectory($"{StoragePath.ProxiesRoot}/{folder}");
        var fileSystem = WritableFileSystem();
        fileSystem.Directory.Returns(folders.Directory);
        fileSystem.File.Create(Arg.Is<string>(p => p.StartsWith($"{StoragePath.ProxiesRoot}/{folder}/", StringComparison.Ordinal)))
            .Returns(_ => throw new UnauthorizedAccessException("Access to the path is denied."));
        return fileSystem;
    }

    private static IFileSystem WritableFileSystem()
    {
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.File.Create(Arg.Any<string>()).Returns(_ => new MockFileSystem().File.Create("/probe"));
        return fileSystem;
    }
}
