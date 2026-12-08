using Anichron.Worker.Ingestion.Proxy;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;

namespace Anichron.Tests.Integration.Video;

public sealed class WorkerImage : IAsyncLifetime
{
    private const string Tag = "anichron-worker-base:integration";

    private readonly SystemProcessLauncher host = new();
    private IContainer? container;

    public string WorkDirectory { get; } = Directory.CreateTempSubdirectory("anichron-video-").FullName;

    public string HlgPatches => Path.Combine(WorkDirectory, "hlg-patches.mov");

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var context = Directory.CreateTempSubdirectory("anichron-worker-dockerfile-").FullName;
        await File.WriteAllBytesAsync(Path.Combine(context, "Dockerfile"), Fixture("Worker.Dockerfile"), ct);
        var build = await host.RunAsync("docker", ["build", "--target", "base", "--tag", Tag, context], ct);
        build.ExitCode.Should().Be(0, build.StandardError);
        Directory.Delete(context, recursive: true);
        await File.WriteAllBytesAsync(HlgPatches, Fixture("hlg-patches.mov"), ct);

        container = new ContainerBuilder(Tag)
            .WithEntrypoint("sleep", "infinity")
            .WithBindMount(WorkDirectory, WorkDirectory)
            .Build();
        await container.StartAsync(ct);
    }

    public async ValueTask DisposeAsync()
    {
        if (container is not null)
            await container.DisposeAsync();
        Directory.Delete(WorkDirectory, recursive: true);
    }

    internal IProcessLauncher Launcher => new DockerExec(host, container!.Id);

    private static byte[] Fixture(string name)
    {
        using var stream = typeof(WorkerImage).Assembly.GetManifestResourceStream($"Fixtures.{name}")!;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private sealed class DockerExec(SystemProcessLauncher host, string containerId) : IProcessLauncher
    {
        public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, CancellationToken ct)
            => host.RunAsync("docker", ["exec", containerId, fileName, .. arguments], ct);
    }
}
