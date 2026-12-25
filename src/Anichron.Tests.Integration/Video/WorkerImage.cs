using Anichron.Testing.Time;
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

    public const string HlgPatches = "hlg-patches.mov";
    public const string P3Patches = "p3-patches.mov";
    public const string PqPatches = "pq-patches.mov";

    public string PathOf(string clip) => Path.Combine(WorkDirectory, clip);

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        var context = Directory.CreateTempSubdirectory("anichron-worker-dockerfile-").FullName;
        await File.WriteAllBytesAsync(Path.Combine(context, "Dockerfile"), Fixture("Worker.Dockerfile"), ct);
        var build = await host.RunAsync("docker", ["build", "--target", "base", "--tag", Tag, context], ct);
        build.ExitCode.Should().Be(0, build.StandardError);
        Directory.Delete(context, recursive: true);
        foreach (var clip in new[] { HlgPatches, P3Patches, PqPatches })
            await File.WriteAllBytesAsync(PathOf(clip), Fixture(clip), ct);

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
            => host.RunAsync("docker", ["exec", containerId, fileName, .. arguments], ct).WaitAsync(Timeline.DefaultSilenceLimit, ct);
    }
}
