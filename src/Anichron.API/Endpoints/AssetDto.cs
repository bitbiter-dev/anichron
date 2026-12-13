namespace Anichron.API.Endpoints;

public sealed record AssetDto(
    Guid Id,
    string MediaType,
    int Year,
    int Month,
    int Day,
    int? Width,
    int? Height,
    int? DurationSeconds,
    AssetProxyUrls Proxies,
    string? Blurhash,
    string? LivePhotoVideoUrl,
    AssetInteractionDto Interaction,
    AssetBurstDto? Burst);

public sealed record ListedAssetDto(
    Guid Id,
    string MediaType,
    int? Width,
    int? Height,
    int? DurationSeconds,
    AssetProxyUrls Proxies,
    string? Blurhash,
    string? LivePhotoVideoUrl,
    AssetInteractionDto Interaction);

public sealed record AssetDateDto(int Year, int Month, int Day);

public sealed record AssetProxyUrls(string? Thumbnail, string? Preview, string? CompactPreview, string? Video);

public sealed record AssetBurstDto(Guid BurstId, bool IsCover, int Count);

public sealed record AssetInteractionDto(bool Starred, bool Liked, bool Hidden, double DisplayWeight);

public sealed record HiddenAssetDto(ListedAssetDto Asset, AssetDateDto? Taken, Instant HiddenAt);

public sealed record HiddenAssetsPageDto(IReadOnlyList<HiddenAssetDto> Items, string? Next, int Total);

public sealed record UndatedAssetDto(ListedAssetDto Asset, Instant ModifiedAt);

public sealed record UndatedAssetsPageDto(IReadOnlyList<UndatedAssetDto> Items, string? Next, int Total);

public sealed record SoftDeletedAssetDto(
    Guid Id,
    string MediaType,
    int? Year,
    int? Month,
    int? Day,
    int? Width,
    int? Height,
    int? DurationSeconds,
    AssetProxyUrls Proxies,
    string? Blurhash,
    string? LivePhotoVideoUrl,
    string Path,
    Instant LastSeenInStorage,
    string Reason);

public sealed record SoftDeletedAssetsPageDto(IReadOnlyList<SoftDeletedAssetDto> Items, string? Next, int Total);
