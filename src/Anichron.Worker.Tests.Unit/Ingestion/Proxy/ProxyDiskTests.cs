using Anichron.Core;
using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using Microsoft.Extensions.Options;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion.Proxy;

public sealed class ProxyDiskTests
{
    [Theory]
    [InlineData(1_001, 1_000, 0, true)]
    [InlineData(1_000, 1_000, 0, false)]
    [InlineData(999, 1_000, 0, false)]
    [InlineData(1_501, 1_000, 500, true)]
    [InlineData(1_500, 1_000, 500, false)]
    [InlineData(1_000, 0, 999, true)]
    [InlineData(1_000, 0, 1_000, false)]
    public void Fits_IsTrueOnlyWhenFreeLessReserveIsAboveTheBytes(long free, long reserve, long bytes, bool fits)
        => new ProxyDiskSpace(free, reserve).Fits(bytes).Should().Be(fits);

    [Theory]
    [InlineData(1_001, 1_000, false)]
    [InlineData(1_000, 1_000, true)]
    [InlineData(999, 1_000, true)]
    public void IsShort_IsTrueOnceNoMoreThanTheReserveIsFree(long free, long reserve, bool isShort)
        => new ProxyDiskSpace(free, reserve).IsShort.Should().Be(isShort);

    [Fact]
    public void Measure_ReadsTheProxyRootsFreeSpaceAndTheReserveInDecimalGigabytes()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.AddDirectory(StoragePath.ProxiesRoot);
        fileSystem.AddDrive("/", new MockDriveData { AvailableFreeSpace = 7_000_000_000, TotalSize = 10_000_000_000 });
        var disk = new ProxyDisk(fileSystem, Options.Create(new WorkerSettings { ProxyReserveGigabytes = 2.5 }));

        disk.Measure().Should().Be(new ProxyDiskSpace(7_000_000_000, 2_500_000_000));
    }

    [Fact]
    public void ProxyReserveGigabytes_DefaultsToFive()
        => new WorkerSettings().ProxyReserveGigabytes.Should().Be(5);
}
