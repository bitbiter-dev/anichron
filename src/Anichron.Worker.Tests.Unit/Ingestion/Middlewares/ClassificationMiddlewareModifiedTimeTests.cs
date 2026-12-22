using Anichron.Core.Domain;
using NodaTime;
using static Anichron.Worker.Tests.Unit.Ingestion.Middlewares.ClassificationFixture;

namespace Anichron.Worker.Tests.Unit.Ingestion.Middlewares;

public sealed class ClassificationMiddlewareModifiedTimeTests
{
    private static readonly Instant Stamped = Instant.FromUtc(2020, 1, 1, 0, 0);

    private static MediaAsset Stored(string filePath, string contentHash = "abc123", Guid? id = null) => new()
    {
        Id = id ?? Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee"),
        StorageConfigId = ConfigId,
        FilePath = filePath,
        FileName = Path.GetFileName(filePath),
        ContentHash = contentHash,
        LastSeenInStorage = FirstSeen,
        FileModifiedAt = Stamped,
    };

    [Fact]
    public async Task InvokeAsync_UnchangedFileTouched_StoresItsNewModifiedTimeAsync()
    {
        var fx = new ClassificationFixture();
        fx.FileSystem.AddModified("/abs/2023/photo.jpg", ModifiedFiles.Photo);
        var stored = Stored("2023/photo.jpg");
        fx.Store(stored);

        await fx.Build().InvokeAsync(Single("2023/photo.jpg", fx.FileSystem), NoOpNextAsync, CancellationToken.None);

        stored.FileModifiedAt.Should().Be(ModifiedFiles.PhotoStored);
    }

    [Fact]
    public async Task InvokeAsync_MovedFile_StoresTheModifiedTimeOfItsNewPathAsync()
    {
        var fx = new ClassificationFixture();
        fx.FileSystem.AddModified("/abs/2024/renamed.jpg", ModifiedFiles.Photo);
        var stored = Stored("2023/photo.jpg");
        fx.Store(stored);

        await fx.Build().InvokeAsync(Single("2024/renamed.jpg", fx.FileSystem), NoOpNextAsync, CancellationToken.None);

        stored.FileModifiedAt.Should().Be(ModifiedFiles.PhotoStored);
    }

    [Fact]
    public async Task InvokeAsync_AutoRestoredFile_StoresItsModifiedTimeAsync()
    {
        var fx = new ClassificationFixture();
        fx.FileSystem.AddModified("/abs/photo.jpg", ModifiedFiles.Photo);
        var stored = Stored("photo.jpg");
        stored.IsSoftDeleted = true;
        stored.SoftDeleteReason = SoftDeleteReason.Missing;
        fx.Store(stored);

        await fx.Build().InvokeAsync(Single("photo.jpg", fx.FileSystem), NoOpNextAsync, CancellationToken.None);

        stored.Should().BeEquivalentTo(new { IsSoftDeleted = false, FileModifiedAt = ModifiedFiles.PhotoStored });
    }

    [Fact]
    public async Task InvokeAsync_UnchangedLivePhoto_EachRowStoresItsOwnFilesModifiedTimeAsync()
    {
        var fx = new ClassificationFixture();
        fx.FileSystem.AddModified("/abs/photo.heic", ModifiedFiles.Photo);
        fx.FileSystem.AddModified("/abs/photo.mov", ModifiedFiles.Video);
        var heic = Stored("photo.heic");
        var mov = Stored("photo.mov", "cafebabe", Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
        heic.PairedAssetId = mov.Id;
        fx.Store(heic, LivePhotoVideo(mov));

        await fx.Build().InvokeAsync(Pair(files: fx.FileSystem), NoOpNextAsync, CancellationToken.None);

        (heic.FileModifiedAt, mov.FileModifiedAt).Should().Be((ModifiedFiles.PhotoStored, ModifiedFiles.VideoStored));
    }

    [Fact]
    public async Task InvokeAsync_LivePhotoVideoEditedInPlace_StoresTheVideosNewModifiedTimeAsync()
    {
        var fx = new ClassificationFixture();
        fx.FileSystem.AddModified("/abs/photo.mov", ModifiedFiles.Video);
        var heic = Stored("photo.heic");
        var mov = Stored("photo.mov", "0ldm0v", Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
        heic.PairedAssetId = mov.Id;
        fx.Store(heic, LivePhotoVideo(mov));

        await fx.Build().InvokeAsync(Pair(files: fx.FileSystem), NoOpNextAsync, CancellationToken.None);

        mov.Should().BeEquivalentTo(new { ContentHash = "cafebabe", FileModifiedAt = ModifiedFiles.VideoStored });
    }

    [Fact]
    public async Task InvokeAsync_UndatedFileTouched_StaysUndatedAsync()
    {
        var fx = new ClassificationFixture();
        fx.FileSystem.AddModified("/abs/photo.jpg", ModifiedFiles.Photo);
        var stored = Stored("photo.jpg");
        fx.Store(stored);

        await fx.Build().InvokeAsync(Single("photo.jpg", fx.FileSystem), NoOpNextAsync, CancellationToken.None);

        stored.Should().BeEquivalentTo(new { Captured = (CaptureDate?)null, FileModifiedAt = ModifiedFiles.PhotoStored });
    }
}
