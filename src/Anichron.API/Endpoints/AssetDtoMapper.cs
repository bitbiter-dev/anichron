using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using System.Diagnostics;

namespace Anichron.API.Endpoints;

internal static class AssetDtoMapper
{
    private sealed record Media(
        string MediaType, int? Width, int? Height, int? DurationSeconds, AssetProxyUrls Proxies, string? LivePhotoVideoUrl);

    internal static AssetDto ToDto(AssetView view, AssetBurstDto? burst)
    {
        var media = MediaOf(view.Media);
        return new AssetDto(
            view.Id,
            media.MediaType,
            view.Year!.Value,
            view.Month!.Value,
            view.Day!.Value,
            media.Width,
            media.Height,
            media.DurationSeconds,
            media.Proxies,
            view.Media.Blurhash,
            media.LivePhotoVideoUrl,
            InteractionOf(view),
            burst);
    }

    internal static AssetDto ToDto(FlashbackMemory memory)
        => ToDto(memory.View, memory.Burst is { } burst ? new AssetBurstDto(burst.BurstId, IsCover: true, burst.Count) : null);

    internal static SoftDeletedAssetDto ToDto(SoftDeletedAssetView view)
    {
        var media = MediaOf(view.Media);
        return new SoftDeletedAssetDto(
            view.Id,
            media.MediaType,
            view.Year,
            view.Month,
            view.Day,
            media.Width,
            media.Height,
            media.DurationSeconds,
            media.Proxies,
            view.Media.Blurhash,
            media.LivePhotoVideoUrl,
            view.FilePath,
            view.LastSeenInStorage,
            view.Reason.ToString());
    }

    internal static AssetInteractionDto ToDto(InteractionState state)
        => new(state.Starred, state.Liked, state.Hidden, FlashbackWeight.For(state.Liked));

    internal static ListedAssetDto ToListedDto(AssetView view)
    {
        var media = MediaOf(view.Media);
        return new ListedAssetDto(
            view.Id,
            media.MediaType,
            media.Width,
            media.Height,
            media.DurationSeconds,
            media.Proxies,
            view.Media.Blurhash,
            media.LivePhotoVideoUrl,
            InteractionOf(view));
    }

    internal static ShelfCoverDto ToCoverDto(AssetMedia media)
    {
        var published = MediaOf(media);
        return new ShelfCoverDto(media.Id, published.MediaType, published.Proxies.Thumbnail, media.Blurhash);
    }

    internal static AssetDateDto? DateOf(AssetView view)
        => view is { Year: { } year, Month: { } month, Day: { } day } ? new AssetDateDto(year, month, day) : null;

    private static AssetInteractionDto InteractionOf(AssetView view)
        => ToDto(new InteractionState(view.IsStarred, view.IsLiked, view.HiddenAt is not null));

    private static Media MediaOf(AssetMedia media)
    {
        var swapsAxes = media.Orientation is { } orientation && ExifOrientation.SwapsAxes(orientation);
        var liveVideoUrl = media is { PairedMovHasVideo: true, PairedMovId: { } movId, PairedMovContentHash: { } movHash }
            ? ProxyKinds.UrlOf(movId, ProxyType.WebVideo, movHash)
            : null;

        return new Media(
            Published(media.MediaType, liveVideoUrl is not null).ToString(),
            swapsAxes ? media.Height : media.Width,
            swapsAxes ? media.Width : media.Height,
            media.MediaType == MediaType.Video ? media.DurationInSeconds : null,
            new AssetProxyUrls(
                media.HasThumbnail ? ProxyKinds.UrlOf(media.Id, ProxyType.Thumbnail, media.ContentHash) : null,
                media.HasPreview ? ProxyKinds.UrlOf(media.Id, ProxyType.FullPreview, media.ContentHash) : null,
                media.HasCompactPreview ? ProxyKinds.UrlOf(media.Id, ProxyType.CompactPreview, media.ContentHash) : null,
                media.HasVideo ? ProxyKinds.UrlOf(media.Id, ProxyType.WebVideo, media.ContentHash) : null),
            liveVideoUrl);
    }

    private static PublishedMediaType Published(MediaType type, bool playsLive)
        => type switch
        {
            MediaType.Image => PublishedMediaType.Image,
            MediaType.Video => PublishedMediaType.Video,
            MediaType.LivePhoto => playsLive ? PublishedMediaType.LivePhoto : PublishedMediaType.Image,
            _ => throw new UnreachableException($"MediaType {type} has no published value."),
        };
}
