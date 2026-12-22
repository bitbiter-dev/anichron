using Anichron.Core.Data;
using Anichron.Core.Domain;
using Anichron.Testing.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Anichron.Core.Tests.Unit.Data;

public sealed class ModelInvariantsTests
{
    [Fact]
    public void ContentHash_IsUniqueOnlyPerStorageConfigAndOnlyAmongActiveAssets()
    {
        using var context = AnichronDbContexts.NpgsqlModel();
        var mediaAsset = context.Model.FindEntityType(typeof(MediaAsset))!;

        var uniqueWithHash = mediaAsset.GetIndexes()
            .Where(index => index.IsUnique && index.Properties.Any(p => p.Name == nameof(MediaAsset.ContentHash)))
            .ToList();

        var index = uniqueWithHash.Should().ContainSingle(
            "dedup is config-scoped; a unique index on ContentHash alone would merge two users' identical files").Which;
        index.Properties.Select(p => p.Name).Should().Equal(nameof(MediaAsset.StorageConfigId), nameof(MediaAsset.ContentHash));
        index.GetFilter().Should().Be("\"IsSoftDeleted\" = false");
        index.GetDatabaseName().Should().Be(MediaAssetIndexNames.ActiveContentHashUnique);
    }

    [Fact]
    public void SoftDeletedRows_AreIndexedByStorageConfigAndContentHash()
    {
        using var context = AnichronDbContexts.NpgsqlModel();
        var mediaAsset = context.Model.FindEntityType(typeof(MediaAsset))!;

        var index = mediaAsset.GetIndexes()
            .Should().ContainSingle(index => index.GetDatabaseName() == MediaAssetIndexNames.SoftDeletedContentHash).Which;
        index.IsUnique.Should().BeFalse();
        index.Properties.Select(p => p.Name).Should().Equal(nameof(MediaAsset.StorageConfigId), nameof(MediaAsset.ContentHash));
        index.GetFilter().Should().Be("\"IsSoftDeleted\" = true");
    }

    [Fact]
    public void PairedAssetId_IsUniqueAcrossActiveAndSoftDeletedRows()
    {
        using var context = AnichronDbContexts.NpgsqlModel();
        var mediaAsset = context.Model.FindEntityType(typeof(MediaAsset))!;

        var index = mediaAsset.GetIndexes()
            .Should().ContainSingle(index => index.GetDatabaseName() == "IX_MediaAssets_PairedAssetId").Which;
        index.IsUnique.Should().BeTrue("a Live Photo's video has at most one photo");
        index.Properties.Select(p => p.Name).Should().Equal(nameof(MediaAsset.PairedAssetId));
        index.GetFilter().Should().BeNull("a soft-deleted photo keeps its pointer, so it holds its video too");
    }

    [Fact]
    public void EnumColumns_AreStoredAsTheirNames()
    {
        using var context = AnichronDbContexts.NpgsqlModel();
        var enums = context.Model.GetEntityTypes()
            .SelectMany(entity => entity.GetProperties())
            .Where(property => (Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType).IsEnum)
            .ToList();

        enums.Should().NotBeEmpty();
        enums.Where(property => property.GetTypeMapping().Converter?.GetType().GetGenericTypeDefinition() != typeof(EnumToStringConverter<>))
            .Select(property => $"{property.DeclaringType.DisplayName()}.{property.Name}")
            .Should().BeEmpty("raw SQL writes an enum column's value as the member's ToString()");
    }

    [Fact]
    public void SoftDeleteReason_IsStoredAsTextAndSetExactlyOnSoftDeletedRows()
    {
        using var context = AnichronDbContexts.NpgsqlModel();
        var mediaAsset = context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(MediaAsset))!;

        var reason = mediaAsset.GetProperty(nameof(MediaAsset.SoftDeleteReason));
        reason.IsNullable.Should().BeTrue();
        reason.GetProviderClrType().Should().Be<string>();
        var constraint = mediaAsset.GetCheckConstraints().Should().ContainSingle().Which;
        constraint.Name.Should().Be(MediaAssetIndexNames.SoftDeleteReasonSetWhenSoftDeleted);
        constraint.Sql.Should().Be("\"IsSoftDeleted\" = (\"SoftDeleteReason\" IS NOT NULL)");
    }

    [Fact]
    public void Interactions_AreUniquePerUserAndAssetUnderTheNameTheWriterRetriesOn()
    {
        using var context = AnichronDbContexts.NpgsqlModel();
        var interaction = context.Model.FindEntityType(typeof(AssetInteraction))!;

        var index = interaction.GetIndexes().Where(index => index.IsUnique).Should().ContainSingle().Which;
        index.Properties.Select(p => p.Name).Should().Equal(nameof(AssetInteraction.UserId), nameof(AssetInteraction.AssetId));
        index.GetDatabaseName().Should().Be(InteractionIndexNames.OnePerUserAndAsset);
    }

    [Fact]
    public void SeenDays_AreKeyedByUserAndDateUnderTheNameTheWriterCatches()
    {
        using var context = AnichronDbContexts.NpgsqlModel();
        var seenDay = context.Model.FindEntityType(typeof(SeenDay))!;

        var key = seenDay.FindPrimaryKey()!;
        key.Properties.Select(p => p.Name).Should().Equal(nameof(SeenDay.UserId), nameof(SeenDay.Date));
        key.GetName().Should().Be(SeenDayKeyNames.OnePerUserAndDate);
        seenDay.GetProperty(nameof(SeenDay.Date)).GetColumnType().Should().Be("date");
    }

    [Fact]
    public void SeenDays_GoWithTheirUser()
    {
        using var context = AnichronDbContexts.NpgsqlModel();
        var seenDay = context.Model.FindEntityType(typeof(SeenDay))!;

        var user = seenDay.GetForeignKeys().Should().ContainSingle().Which;
        user.PrincipalEntityType.ClrType.Should().Be<User>();
        user.DeleteBehavior.Should().Be(DeleteBehavior.Cascade);
    }

    [Fact]
    public void LibraryVisits_AreKeyedByUserAndListStoredAsText()
    {
        using var context = AnichronDbContexts.NpgsqlModel();
        var visit = context.Model.FindEntityType(typeof(LibraryVisit))!;

        var key = visit.FindPrimaryKey()!;
        key.Properties.Select(p => p.Name).Should().Equal(nameof(LibraryVisit.UserId), nameof(LibraryVisit.List));
        visit.GetProperty(nameof(LibraryVisit.List)).GetColumnType().Should().Be("text");
    }

    [Fact]
    public void LibraryVisits_GoWithTheirUser()
    {
        using var context = AnichronDbContexts.NpgsqlModel();
        var visit = context.Model.FindEntityType(typeof(LibraryVisit))!;

        var user = visit.GetForeignKeys().Should().ContainSingle().Which;
        user.PrincipalEntityType.ClrType.Should().Be<User>();
        user.DeleteBehavior.Should().Be(DeleteBehavior.Cascade);
    }

    [Fact]
    public void MediaAssets_RecordWhenTheyArrivedAsARequiredTimestamp()
    {
        using var context = AnichronDbContexts.NpgsqlModel();
        var arrivedAt = context.Model.FindEntityType(typeof(MediaAsset))!.GetProperty(nameof(MediaAsset.ArrivedAt));

        arrivedAt.IsNullable.Should().BeFalse();
        arrivedAt.GetColumnType().Should().Be("timestamp with time zone");
    }

    [Fact]
    public void Interactions_RecordWhenHiddenAsANullableTimestampAndNoFlag()
    {
        using var context = AnichronDbContexts.NpgsqlModel();
        var interaction = context.Model.FindEntityType(typeof(AssetInteraction))!;

        var hiddenAt = interaction.GetProperty(nameof(AssetInteraction.HiddenAt));
        hiddenAt.IsNullable.Should().BeTrue();
        hiddenAt.GetColumnType().Should().Be("timestamp with time zone");
        interaction.FindProperty("IsHidden").Should().BeNull();
    }

    [Fact]
    public void RunningWorkItems_AreUniquePerStorageConfigUnderTheNameTheClaimRecognises()
    {
        using var context = AnichronDbContexts.NpgsqlModel();
        var workItem = context.Model.FindEntityType(typeof(WorkItem))!;

        var index = workItem.GetIndexes()
            .Should().ContainSingle(index => index.GetDatabaseName() == WorkItemIndexNames.RunningStorageConfigUnique).Which;
        index.IsUnique.Should().BeTrue();
        index.Properties.Select(p => p.Name).Should().Equal(nameof(WorkItem.StorageConfigId));
        index.GetFilter().Should().Be("\"Status\" = 'Running' AND \"StorageConfigId\" IS NOT NULL");
    }

    [Fact]
    public void WorkItemIndexFilters_NameTheStatusesAsTheyAreStored()
    {
        using var context = AnichronDbContexts.NpgsqlModel();
        var workItem = context.Model.FindEntityType(typeof(WorkItem))!;

        workItem.GetIndexes()
            .Where(index => index.GetFilter() is not null)
            .Select(index => (index.GetDatabaseName(), index.GetFilter()))
            .Should().BeEquivalentTo(new (string?, string?)[]
            {
                ("ix_workitems_claim", "\"Status\" = 'Queued'"),
                (WorkItemIndexNames.QueuedDedupKeyUnique, "\"Status\" = 'Queued' AND \"DedupKey\" IS NOT NULL"),
                (WorkItemIndexNames.RunningStorageConfigUnique, "\"Status\" = 'Running' AND \"StorageConfigId\" IS NOT NULL"),
                ("ix_workitems_lease", "\"Status\" = 'Running'"),
            });
    }

    [Fact]
    public void QueryFilters_AreSoftDeleteOnly()
    {
        using var context = AnichronDbContexts.NpgsqlModel();

        var filters = context.Model.GetEntityTypes()
            .SelectMany(entity => entity.GetDeclaredQueryFilters()
                .Select(filter => (Entity: entity.ClrType.Name, Expression: filter.Expression!.ToString())))
            .ToList();

        filters.Select(filter => filter.Entity).Should().BeEquivalentTo(
            [nameof(MediaAsset), nameof(Metadata), nameof(ProxyFile), nameof(AssetInteraction), nameof(Burst), nameof(BurstCheck)],
            "soft-delete is the only global filter: on the asset and on what hangs off it, one filter each");
        filters.Should().AllSatisfy(filter => filter.Expression.Should().Contain(
            nameof(MediaAsset.IsSoftDeleted),
            "per-user rules (hidden, ownership) stay query-level, because the Worker shares the context and has no user"));
    }

    [Fact]
    public void BurstCover_IsSetToNullWhenItsAssetIsDeleted()
    {
        using var context = AnichronDbContexts.NpgsqlModel();
        var burst = context.Model.FindEntityType(typeof(Burst))!;

        var cover = burst.GetForeignKeys().Should().ContainSingle(
            "a burst points at one asset, its cover; the members point at the burst").Which;
        cover.Properties.Select(p => p.Name).Should().Equal(nameof(Burst.PrimaryAssetId));
        cover.IsRequired.Should().BeFalse();
        cover.DeleteBehavior.Should().Be(DeleteBehavior.SetNull,
            "a storage config's removal cascades to its assets and must not fail on a burst's cover");
    }

    [Fact]
    public void IngestionFailures_AreOnePerStorageConfigAndPathAndGoWithTheirConfig()
    {
        using var context = AnichronDbContexts.NpgsqlModel();
        var failure = context.Model.FindEntityType(typeof(IngestionFailure))!;

        failure.FindPrimaryKey()!.Properties.Select(p => p.Name)
            .Should().Equal(nameof(IngestionFailure.StorageConfigId), nameof(IngestionFailure.FilePath));
        var config = failure.GetForeignKeys().Should().ContainSingle().Which;
        config.PrincipalEntityType.ClrType.Should().Be<UserStorageConfig>();
        config.Properties.Select(p => p.Name).Should().Equal(nameof(IngestionFailure.StorageConfigId));
        config.DeleteBehavior.Should().Be(DeleteBehavior.Cascade);
        failure.GetProperty(nameof(IngestionFailure.Reason)).GetMaxLength().Should().Be(500);
    }
}
