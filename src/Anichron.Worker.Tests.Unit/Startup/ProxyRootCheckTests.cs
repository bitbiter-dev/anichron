using Anichron.Core;
using Anichron.Worker.Startup;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Startup;

public sealed class ProxyRootCheckTests
{
    private const string Remedy = " The folder mounted there must belong to the Worker's user, uid 4242: "
        + "run `chown -R 4242:4242` on it on the host (docs/self-hosting.md, \"Storage\").";

    [Fact]
    public async Task StartAsync_AWritableProxyRoot_StartsAndLeavesNothingBehindAsync()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.Directory.CreateDirectory(StoragePath.ProxiesRoot);
        fileSystem.AddFile($"{StoragePath.ProxiesRoot}/kept", new MockFileData("a proxy"));

        await CheckOf(fileSystem).StartAsync(TestContext.Current.CancellationToken);

        fileSystem.Directory.EnumerateFileSystemEntries(StoragePath.ProxiesRoot, "*", SearchOption.AllDirectories)
            .Should().Equal($"{StoragePath.ProxiesRoot}/kept");
    }

    [Fact]
    public async Task StartAsync_AWritableProxyRoot_WritesAFileThereAsync()
    {
        var fileSystem = WritableFileSystem();

        await CheckOf(fileSystem).StartAsync(TestContext.Current.CancellationToken);

        fileSystem.File.Received(1).Create(Arg.Is<string>(p => p.StartsWith(StoragePath.ProxiesRoot + "/", StringComparison.Ordinal)));
        fileSystem.File.Received(1).Delete(Arg.Is<string>(p => p.StartsWith(StoragePath.ProxiesRoot + "/", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task StartAsync_TheProxyRootDeniesTheWrite_StopsTheStartNamingTheFolderAndTheChownAsync()
    {
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.File.Create(Arg.Any<string>()).Returns(_ => throw new UnauthorizedAccessException("Access to the path is denied."));

        var start = () => CheckOf(fileSystem).StartAsync(TestContext.Current.CancellationToken);

        (await start.Should().ThrowAsync<InvalidOperationException>()).WithMessage(
            "The Worker cannot write to /data/proxies: Access to the path is denied." + Remedy);
    }

    [Fact]
    public async Task StartAsync_TheProxyRootIsMissing_StopsTheStartAsync()
    {
        var start = () => CheckOf(new MockFileSystem()).StartAsync(TestContext.Current.CancellationToken);

        (await start.Should().ThrowAsync<InvalidOperationException>())
            .WithMessage("The Worker cannot write to /data/proxies: *" + Remedy)
            .WithInnerException<DirectoryNotFoundException>();
    }

    [Fact]
    public async Task StartAsync_TheDeleteFails_StopsTheStartAsync()
    {
        var fileSystem = WritableFileSystem();
        fileSystem.File.When(f => f.Delete(Arg.Any<string>())).Do(_ => throw new IOException("Read-only file system"));

        var start = () => CheckOf(fileSystem).StartAsync(TestContext.Current.CancellationToken);

        await start.Should().ThrowAsync<InvalidOperationException>().WithMessage("*Read-only file system*");
    }

    private static ProxyRootCheck CheckOf(IFileSystem fileSystem) => new(fileSystem, () => 4242);

    private static IFileSystem WritableFileSystem()
    {
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.File.Create(Arg.Any<string>()).Returns(_ => new MockFileSystem().File.Create("/probe"));
        return fileSystem;
    }
}
