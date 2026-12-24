using Anichron.Core;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Startup;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Startup;

public sealed class ProxyRootCheckTests
{
    private const string Remedy = " The folder mounted at /data/proxies and everything in it must belong to the Worker's user, uid 4242: "
        + "docs/self-hosting.md, \"Storage\", has the command.";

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
    public async Task StartAsync_TheProxyRootDeniesTheWrite_StopsTheStartNamingTheFolderAndTheUidAsync()
    {
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.File.Create(Arg.Any<string>()).Returns(_ => throw new UnauthorizedAccessException("Access to the path is denied."));

        var start = () => CheckOf(fileSystem).StartAsync(TestContext.Current.CancellationToken);

        (await start.Should().ThrowAsync<InvalidOperationException>()).WithMessage(
            "The Worker cannot write to /data/proxies: Access to the path is denied." + Remedy);
    }

    [Fact]
    public async Task StartAsync_AHashFolderDeniesTheWrite_StopsTheStartNamingItAsync()
    {
        var fileSystem = FileSystemDenying("3f");

        var start = () => CheckOf(fileSystem).StartAsync(TestContext.Current.CancellationToken);

        (await start.Should().ThrowAsync<InvalidOperationException>()).WithMessage(
            "The Worker cannot write to /data/proxies/3f: Access to the path is denied." + Remedy);
    }

    [Fact]
    public async Task StartAsync_AFolderThatIsNoHashFolderDeniesTheWrite_StartsAsync()
    {
        var fileSystem = FileSystemDenying("lost+found");

        var start = () => CheckOf(fileSystem).StartAsync(TestContext.Current.CancellationToken);

        await start.Should().NotThrowAsync();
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

    [Theory]
    [InlineData(28)]
    [InlineData(122)]
    public async Task StartAsync_TheProxyRootIsOutOfSpace_StartsWithAWarningAsync(int error)
    {
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.File.Create(Arg.Any<string>()).Returns(_ => throw new IOException("No space left on device", error));
        var logger = new FakeLogger<ProxyRootCheck>();

        await CheckOf(fileSystem, logger).StartAsync(TestContext.Current.CancellationToken);

        logger.Collector.GetSnapshot().Should().ContainSingle().Which.Should().Match<FakeLogRecord>(r =>
            r.Level == LogLevel.Warning && r.Message == OutOfSpace("/data/proxies"));
        fileSystem.File.DidNotReceive().Delete(Arg.Any<string>());
    }

    [Fact]
    public async Task StartAsync_AHashFolderIsOutOfSpace_StartsWithAWarningNamingItAsync()
    {
        var fileSystem = FileSystemFailing("3f", () => new IOException("No space left on device", 28));
        var logger = new FakeLogger<ProxyRootCheck>();

        await CheckOf(fileSystem, logger).StartAsync(TestContext.Current.CancellationToken);

        logger.Collector.GetSnapshot().Should().ContainSingle().Which.Message.Should().Be(OutOfSpace("/data/proxies/3f"));
    }

    [Fact]
    public async Task StartAsync_TheProxyRootAndAHashFolderAreOutOfSpace_WarnsOnceNamingTheRootAsync()
    {
        var fileSystem = FileSystemFailing("3f", () => new IOException("No space left on device", 28));
        fileSystem.File.Create(Arg.Is<string>(p => p.StartsWith($"{StoragePath.ProxiesRoot}/.", StringComparison.Ordinal)))
            .Returns(_ => throw new IOException("No space left on device", 28));
        var logger = new FakeLogger<ProxyRootCheck>();

        await CheckOf(fileSystem, logger).StartAsync(TestContext.Current.CancellationToken);

        logger.Collector.GetSnapshot().Should().ContainSingle().Which.Message.Should().Be(OutOfSpace("/data/proxies"));
    }

    [Fact]
    public async Task StartAsync_TheProxyRootIsOutOfSpaceAndAHashFolderDeniesTheWrite_StopsTheStartNamingItAsync()
    {
        var fileSystem = FileSystemDenying("3f");
        fileSystem.File.Create(Arg.Is<string>(p => p.StartsWith($"{StoragePath.ProxiesRoot}/.", StringComparison.Ordinal)))
            .Returns(_ => throw new IOException("No space left on device", 28));

        var start = () => CheckOf(fileSystem).StartAsync(TestContext.Current.CancellationToken);

        (await start.Should().ThrowAsync<InvalidOperationException>()).WithMessage(
            "The Worker cannot write to /data/proxies/3f: Access to the path is denied." + Remedy);
    }

    [Fact]
    public async Task StartAsync_TheProxyRootFailsWithAnotherError_StopsTheStartAsync()
    {
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.File.Create(Arg.Any<string>()).Returns(_ => throw new IOException("Read-only file system", 30));
        var logger = new FakeLogger<ProxyRootCheck>();

        var start = () => CheckOf(fileSystem, logger).StartAsync(TestContext.Current.CancellationToken);

        (await start.Should().ThrowAsync<InvalidOperationException>()).WithMessage(
            "The Worker cannot write to /data/proxies: Read-only file system" + Remedy);
        logger.Collector.GetSnapshot().Should().BeEmpty();
    }

    [Fact]
    public async Task StartAsync_AWritableProxyRoot_LogsNothingAsync()
    {
        var logger = new FakeLogger<ProxyRootCheck>();

        await CheckOf(FileSystemDenying("lost+found"), logger).StartAsync(TestContext.Current.CancellationToken);

        logger.Collector.GetSnapshot().Should().BeEmpty();
    }

    private static string OutOfSpace(string folder)
        => $"The disk under {folder} has no space left, or its quota is reached. The Worker starts anyway, so that deleting proxies can free space.";

    private static ProxyRootCheck CheckOf(IFileSystem fileSystem, FakeLogger<ProxyRootCheck>? logger = null)
        => new(fileSystem, new TwoLevelHexShardStrategy(), () => 4242, logger ?? new FakeLogger<ProxyRootCheck>());

    private static IFileSystem FileSystemDenying(string folder)
        => FileSystemFailing(folder, () => new UnauthorizedAccessException("Access to the path is denied."));

    private static IFileSystem FileSystemFailing(string folder, Func<Exception> failure)
    {
        var folders = new MockFileSystem();
        folders.Directory.CreateDirectory($"{StoragePath.ProxiesRoot}/{folder}");
        var fileSystem = WritableFileSystem();
        fileSystem.Directory.Returns(folders.Directory);
        fileSystem.File.Create(Arg.Is<string>(p => p.StartsWith($"{StoragePath.ProxiesRoot}/{folder}/", StringComparison.Ordinal)))
            .Returns(_ => throw failure());
        return fileSystem;
    }

    private static IFileSystem WritableFileSystem()
    {
        var fileSystem = Substitute.For<IFileSystem>();
        fileSystem.File.Create(Arg.Any<string>()).Returns(_ => new MockFileSystem().File.Create("/probe"));
        return fileSystem;
    }
}
