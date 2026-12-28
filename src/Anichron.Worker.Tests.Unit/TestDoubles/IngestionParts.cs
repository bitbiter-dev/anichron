using Anichron.Core;
using Anichron.Core.Data.Repository;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Classification;
using Anichron.Worker.Ingestion.Proxy;
using Microsoft.Extensions.Logging.Testing;
using System.IO.Abstractions;
using static NSubstitute.Substitute;
using IClock = NodaTime.IClock;

namespace Anichron.Worker.Tests.Unit.TestDoubles;

/// <summary>The real collaborators of an ingestion, wired as the Worker wires them; what a test does not name is a substitute.</summary>
/// <param name="repository">Where they keep the assets.</param>
/// <param name="files">Where they keep the files.</param>
internal sealed class IngestionParts(IMediaAssetRepository repository, IFileSystem files)
{
    public IClock Clock { get; init; } = For<IClock>();
    public IGuidFactory Guids { get; init; } = For<IGuidFactory>();
    public IBurstRepository Bursts { get; init; } = For<IBurstRepository>();
    public IReadOnlyList<IVideoProxyGenerator> MovGenerators { get; init; } = [];
    public FakeLogger<StoredContent> StoredContentLogger { get; init; } = new();
    public FakeLogger<PairedMovResolver> MovResolverLogger { get; init; } = new();
    public FakeLogger<KnownFileReconciler> ReconcilerLogger { get; init; } = new();

    public SeenInStorage Seen => new(Clock, files);
    public StoredContent StoredContent => new(repository, Bursts, Seen, StoredContentLogger);
    public PairedMovResolver MovResolver => new(repository, StoredContent, Seen, Guids, MovResolverLogger);
    public KnownFileReconciler Reconciler => new(Seen, repository, StoredContent, Guids, MovProxyWriter, ReconcilerLogger);
    public ProxyStagingWriter StagingWriter => new(files, Clock, Guids, new FakeLogger<ProxyStagingWriter>());

    public PairedMovProxyWriter MovProxyWriter => new(
        MovGenerators, new TwoLevelHexShardStrategy(), StagingWriter, repository, ProxySpaces.Admission(), new FakeLogger<PairedMovProxyWriter>());
}
