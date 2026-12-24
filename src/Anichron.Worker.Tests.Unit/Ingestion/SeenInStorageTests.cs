using Anichron.Core.Domain;
using Anichron.Testing.Data;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Pipeline;
using Anichron.Worker.Tests.Unit.Files;
using Anichron.Worker.Tests.Unit.TestDoubles;
using NodaTime;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Ingestion;

public sealed class SeenInStorageTests
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 10, 9, 0);

    private static (bool LastSeen, bool Modified) StampTracked(Instant storedModifiedAt)
    {
        var fileSystem = new MockFileSystem();
        fileSystem.AddModified("/abs/photo.jpg", ModifiedFiles.Photo);
        var clock = Substitute.For<IClock>();
        clock.GetCurrentInstant().Returns(Now);
        var config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/abs" };
        var asset = new MediaAsset
        {
            Id = Guid.NewGuid(),
            StorageConfigId = config.Id,
            FilePath = "photo.jpg",
            FileName = "photo.jpg",
            ContentHash = "abc123",
            LastSeenInStorage = Instant.FromUtc(2025, 1, 1, 0, 0),
            FileModifiedAt = storedModifiedAt,
        };
        using var db = AnichronDbContexts.InMemory();
        db.MediaAssets.Attach(asset);
        var context = new IngestionContext
        {
            Item = new SingleFileItem("/abs/photo.jpg", "photo.jpg", MediaType.Image),
            Config = config,
            AttemptId = Guid.NewGuid(),
            Space = ProxySpaces.Roomy(),
            Original = FakeOriginalFiles.Held(fileSystem, "/abs/photo.jpg"),
        };

        new SeenInStorage(clock, fileSystem).Stamp(context, asset, "photo.jpg");

        var entry = db.Entry(asset);
        return (entry.Property(a => a.LastSeenInStorage).IsModified, entry.Property(a => a.FileModifiedAt).IsModified);
    }

    [Fact]
    public void Stamp_AtANewPath_MovesTheRowAndReadsThatFilesModifiedTime()
    {
        var fileSystem = new MockFileSystem();
        fileSystem.AddModified("/abs/2019/photo.jpg", ModifiedFiles.Photo);
        var config = new UserStorageConfig { Id = Guid.NewGuid(), UserId = Guid.NewGuid(), RootPath = "/abs" };
        var asset = new MediaAsset { Id = Guid.NewGuid(), StorageConfigId = config.Id, FilePath = "old.jpg", FileName = "old.jpg" };
        var context = new IngestionContext
        {
            Item = new SingleFileItem("/abs/2019/photo.jpg", "2019/photo.jpg", MediaType.Image),
            Config = config,
            AttemptId = Guid.NewGuid(),
            Space = ProxySpaces.Roomy(),
            Original = FakeOriginalFiles.Held(fileSystem, "/abs/2019/photo.jpg"),
        };

        new SeenInStorage(Substitute.For<IClock>(), fileSystem).Stamp(context, asset, "2019/photo.jpg");

        (asset.FilePath, asset.FileName, asset.FileModifiedAt).Should().Be(("2019/photo.jpg", "photo.jpg", ModifiedFiles.PhotoStored));
    }

    [Fact]
    public void Stamp_SameModifiedTime_WritesOnlyWhenTheFileWasSeen()
        => StampTracked(ModifiedFiles.PhotoStored).Should().Be((true, false));

    [Fact]
    public void Stamp_OtherModifiedTime_WritesTheFilesValue()
        => StampTracked(Instant.FromUtc(2020, 1, 1, 0, 0)).Should().Be((true, true));
}
