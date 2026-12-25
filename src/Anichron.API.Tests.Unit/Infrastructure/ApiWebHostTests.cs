using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Anichron.API.Tests.Unit.Infrastructure;

public sealed class ApiWebHostTests
{
    private static string ContentRootOf(ApiWebHost host)
        => host.Services.GetRequiredService<IHostEnvironment>().ContentRootPath;

    [Fact]
    public async Task EachHost_WritesItsConfigurationUnderItsOwnContentRootAsync()
    {
        await using var first = new ApiWebHost();
        await using var second = new ApiWebHost();

        var (firstRoot, secondRoot) = (ContentRootOf(first), ContentRootOf(second));

        firstRoot.Should().NotBe(secondRoot);
        firstRoot.Should().StartWith(Path.GetTempPath());
        File.Exists(Path.Combine(firstRoot, "configuration", "app.ini")).Should().BeTrue();
        File.Exists(Path.Combine(secondRoot, "configuration", "app.ini")).Should().BeTrue();
    }

    [Fact]
    public async Task AHost_OnceDisposed_LeavesNoContentRootBehindAsync()
    {
        var host = new ApiWebHost();
        var root = ContentRootOf(host);

        await host.DisposeAsync();

        Directory.Exists(root).Should().BeFalse();
    }

    [Fact]
    public async Task AHost_DisposedTwice_DisposesQuietlyAsync()
    {
        var host = new ApiWebHost();
        await host.DisposeAsync();

        await FluentActions.Awaiting(() => host.DisposeAsync().AsTask()).Should().NotThrowAsync();
    }
}
