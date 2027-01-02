using Anichron.Core.Domain;
using Anichron.Testing.Domain;
using Anichron.Testing.Files;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Globalization;
using System.Text.Json;

namespace Anichron.Tests.Integration.Data;

/// <summary>The statements scripts/testbed.sh and scripts/testbed-nas.sh run, against the migrated schema.</summary>
/// <param name="server">The PostgreSQL the databases are made on.</param>
public sealed class TestbedSqlTests(PostgresServer server)
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 14, 9, 0);
    private static readonly Guid Mira = Guid.NewGuid();
    private static readonly Guid Alice = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Root(string user) => $"/data/originals/{user}";

    private static MediaAsset Photo(string path, bool softDeleted = false, bool livePhotoVideo = false) => new()
    {
        Id = Guid.NewGuid(),
        FilePath = path,
        FileName = path,
        ContentHash = path,
        MediaType = MediaType.Image,
        IsSoftDeleted = softDeleted,
        SoftDeleteReason = softDeleted ? SoftDeleteReason.Missing : null,
        IsLivePhotoVideo = livePhotoVideo,
        ArrivedAt = Now,
    };

    private async Task<string> DatabaseAsync(params MediaAsset[] mirasAssets)
    {
        var connectionString = await server.CreateMigratedDatabaseAsync(Ct);
        await using var db = PostgresServer.Context(connectionString);
        foreach (var (id, name) in new[] { (Mira, "mira"), (Alice, "alice") })
        {
            db.Users.Add(TestUsers.New(id: id, username: name, email: $"{name}@example.com", passwordHash: "hash"));
            db.StorageConfigs.Add(new UserStorageConfig
            {
                Id = Guid.NewGuid(),
                UserId = id,
                RootPath = Root(name),
                Assets = id == Mira ? mirasAssets : [Photo("a.jpg")],
            });
        }

        await db.SaveChangesAsync(Ct);
        return connectionString;
    }

    private static async Task AddAsync(string connectionString, params object[] rows)
    {
        await using var db = PostgresServer.Context(connectionString);
        db.AddRange(rows);
        await db.SaveChangesAsync(Ct);
    }

    private static string Literal(string value) => $"'{value.Replace("'", "''", StringComparison.Ordinal)}'";

    private static async Task<string> RunAsync(string connectionString, string name, string value, params string[] files)
    {
        var parts = await Task.WhenAll(files.Select(file => File.ReadAllTextAsync(RepositoryFile.Find($"scripts/testbed-sql/{file}.sql"), Ct)));
        var sql = string.Concat(parts)
            .Replace(":'name'", Literal(name), StringComparison.Ordinal)
            .Replace(":'value'", Literal(value), StringComparison.Ordinal);
        await using var source = NpgsqlDataSource.Create(connectionString);
        await using var command = source.CreateCommand(sql);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        (await reader.ReadAsync(Ct)).Should().BeTrue();
        return string.Join(' ', Enumerable.Range(0, reader.FieldCount)
            .Select(i => Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture)));
    }

    private static async Task<Dictionary<string, string>> MarksAsync(string connectionString)
    {
        await using var db = PostgresServer.Context(connectionString);
        var rows = await db.Interactions.IgnoreQueryFilters().Where(i => i.UserId == Mira)
            .Select(i => new { i.Asset.FilePath, i.IsStarred, i.IsLiked, Hidden = i.HiddenAt != null }).ToListAsync(Ct);
        return rows.ToDictionary(
            r => r.FilePath,
            r => string.Join(' ', new[] { r.IsStarred ? "star" : "", r.IsLiked ? "like" : "", r.Hidden ? "hide" : "" }.Where(m => m != "")));
    }

    private static AssetInteraction Interaction(MediaAsset asset, bool starred = false, bool liked = false, bool hidden = false) => new()
    {
        Id = Guid.NewGuid(),
        UserId = Mira,
        AssetId = asset.Id,
        IsStarred = starred,
        IsLiked = liked,
        HiddenAt = hidden ? Now : null,
        ViewCount = 3,
    };

    [Fact]
    public async Task Unlock_ClearsEveryNamesTriesAsync()
    {
        var database = await DatabaseAsync();
        await AddAsync(
            database,
            new SignInFailure { NameHash = [.. Enumerable.Repeat((byte)1, 32)], Failures = 2, ExpiresAt = Now },
            new SignInFailure { NameHash = [.. Enumerable.Repeat((byte)2, 32)], Failures = 5, ExpiresAt = Now });

        (await RunAsync(database, "", "", "unlock")).Should().Be("2");

        await using var db = PostgresServer.Context(database);
        (await db.SignInFailures.CountAsync(Ct)).Should().Be(0);
    }

    [Fact]
    public async Task Unsee_DeletesOnlyTheUsersDays_AndTakesTheNameAsTypedAsync()
    {
        var database = await DatabaseAsync();
        await AddAsync(
            database,
            new SeenDay { UserId = Mira, Date = new(2026, 7, 14), SeenAt = Now },
            new SeenDay { UserId = Mira, Date = new(2026, 7, 15), SeenAt = Now },
            new SeenDay { UserId = Alice, Date = new(2026, 7, 14), SeenAt = Now });

        (await RunAsync(database, " Mira ", "", "unsee")).Should().Be("1 2");

        await using var db = PostgresServer.Context(database);
        (await db.SeenDays.Select(d => d.UserId).ToListAsync(Ct)).Should().Equal(Alice);
    }

    [Fact]
    public async Task Unvisit_DeletesOnlyTheUsersVisitsAsync()
    {
        var database = await DatabaseAsync();
        await AddAsync(
            database,
            new LibraryVisit { UserId = Mira, List = LibraryList.Undated, VisitedAt = Now },
            new LibraryVisit { UserId = Alice, List = LibraryList.Undated, VisitedAt = Now });

        (await RunAsync(database, "mira", "", "unvisit")).Should().Be("1 1");

        await using var db = PostgresServer.Context(database);
        (await db.LibraryVisits.Select(v => v.UserId).ToListAsync(Ct)).Should().Equal(Alice);
    }

    [Fact]
    public async Task DefaultSettings_GivesTheUserWhatANewUserHasAsync()
    {
        var database = await DatabaseAsync();
        await using (var db = PostgresServer.Context(database))
        {
            var mira = await db.Users.SingleAsync(u => u.Id == Mira, Ct);
            (mira.Language, mira.Glass) = ("de", new Glass(4, 0.50m));
            (mira.StoryReactionsEnabled, mira.StoryYearChangeEnabled) = (false, false);
            await db.SaveChangesAsync(Ct);
        }

        (await RunAsync(database, "mira", "", "default-settings")).Should().Be("1 1");

        await using var read = PostgresServer.Context(database);
        IUserSettings stored = await read.Users.SingleAsync(u => u.Id == Mira, Ct);
        IUserSettings fresh = TestUsers.New();
        stored.Should().BeEquivalentTo(fresh, options => options.PreferringDeclaredMemberTypes());
    }

    [Fact]
    public async Task Hide_HidesTheFirstShownMemories_AndKeepsTheirStarsAsync()
    {
        var (a, hidden) = (Photo("a.jpg"), Photo("0.jpg"));
        var database = await DatabaseAsync(
            a, Photo("b.jpg"), Photo("c.jpg"), hidden, Photo("features/x.jpg"), Photo("1.jpg", softDeleted: true), Photo("2.mov", livePhotoVideo: true));
        await AddAsync(database, Interaction(a, starred: true, liked: true), Interaction(hidden, hidden: true));

        (await RunAsync(database, "mira", "2", "hide", "interactions")).Should().Be("1 3 2");

        (await MarksAsync(database)).Should().BeEquivalentTo(
            new Dictionary<string, string> { ["0.jpg"] = "hide", ["a.jpg"] = "star like hide", ["b.jpg"] = "hide" });
        await using var db = PostgresServer.Context(database);
        (await db.Interactions.IgnoreQueryFilters().SingleAsync(i => i.AssetId == a.Id, Ct)).ViewCount.Should().Be(3);
    }

    [Fact]
    public async Task Hide_MoreThanAreShown_HidesNoneAsync()
    {
        var database = await DatabaseAsync(Photo("a.jpg"));

        (await RunAsync(database, "mira", "2", "hide", "interactions")).Should().Be("1 1 0");

        (await MarksAsync(database)).Should().BeEmpty();
    }

    [Fact]
    public async Task Unhide_ShowsTheUsersMemoriesAgainAsync()
    {
        var a = Photo("a.jpg");
        var database = await DatabaseAsync(a);
        await AddAsync(database, Interaction(a, starred: true, hidden: true));

        (await RunAsync(database, "mira", "", "unhide")).Should().Be("1 1");

        (await MarksAsync(database)).Should().Equal(new Dictionary<string, string> { ["a.jpg"] = "star" });
    }

    [Fact]
    public async Task BeforeState_SetsStarsAndHides_KeepsLikes_AndCountsAPathWithoutAnAssetAsync()
    {
        var (a, b) = (Photo("a.jpg"), Photo("b.jpg"));
        var database = await DatabaseAsync(a, b);
        await AddAsync(database, Interaction(a, starred: true, liked: true));

        (await RunAsync(database, "mira", /*lang=json,strict*/ """{"a.jpg":"hide","b.jpg":"star","gone.jpg":"star"}""", "before-state", "interactions"))
            .Should().Be("1 3 2");

        (await MarksAsync(database)).Should().BeEquivalentTo(
            new Dictionary<string, string> { ["a.jpg"] = "like hide", ["b.jpg"] = "star" });
    }

    [Fact]
    public async Task Mark_LikesStarsAndHidesOnStrides_OverWhatIsStoredAsync()
    {
        var photos = Enumerable.Range(1, 9).Select(n => Photo($"{n}.jpg")).ToArray();
        var database = await DatabaseAsync([.. photos, Photo("0.mov", livePhotoVideo: true)]);
        await AddAsync(database, Interaction(photos[2], starred: true, hidden: true));

        (await RunAsync(database, "mira", "", "mark", "interactions")).Should().Be("1 9 5");

        (await MarksAsync(database)).Should().BeEquivalentTo(new Dictionary<string, string>
        {
            ["1.jpg"] = "star",
            ["2.jpg"] = "hide",
            ["3.jpg"] = "like",
            ["6.jpg"] = "star like",
            ["9.jpg"] = "like hide",
        });
    }

    [Fact]
    public async Task MarkingState_NamesTheConfigAtTheRoot_AndCountsTheUsersInteractionsAsync()
    {
        var a = Photo("a.jpg");
        var database = await DatabaseAsync(a);
        await AddAsync(database, Interaction(a, liked: true));
        await using var db = PostgresServer.Context(database);
        var config = await db.StorageConfigs.SingleAsync(c => c.UserId == Mira, Ct);

        (await RunAsync(database, "mira", Root("mira"), "marking-state")).Should().Be($"{config.Id} 1");
    }

    [Fact]
    public async Task Count_ListsTheUsersAssetsWithTheirMarksAsync()
    {
        var (a, b) = (Photo("a.jpg"), Photo("b.jpg", softDeleted: true));
        var database = await DatabaseAsync(a, b);
        await AddAsync(database, Interaction(a, starred: true, hidden: true));

        var row = await RunAsync(database, "mira", "", "count");

        row.Should().StartWith("1 [");
        using var assets = JsonDocument.Parse(row[2..]);
        assets.RootElement.EnumerateArray().Select(asset => (
            asset.GetProperty("id").GetGuid(),
            asset.GetProperty("path").GetString(),
            asset.GetProperty("hash").GetString(),
            asset.GetProperty("deleted").GetBoolean(),
            asset.GetProperty("liked").GetBoolean(),
            asset.GetProperty("starred").GetBoolean(),
            asset.GetProperty("hidden").GetBoolean())).Should().Equal(
            (a.Id, "a.jpg", a.ContentHash, false, false, true, true),
            (b.Id, "b.jpg", b.ContentHash, true, false, false, false));
    }

    [Fact]
    public async Task FailedRun_FailsOnlyTheLastItemThatSucceededAsync()
    {
        var database = await DatabaseAsync();
        var (earlier, last) = (Succeeded(Now), Succeeded(Now + Duration.FromHours(1)));
        await AddAsync(database, earlier, last);

        (await RunAsync(database, "failed", "", "failed-run")).Should().Be("1 1");

        await using var db = PostgresServer.Context(database);
        (await db.WorkItems.ToDictionaryAsync(w => w.Id, w => w.Status, Ct)).Should().BeEquivalentTo(
            new Dictionary<Guid, WorkItemStatus> { [earlier.Id] = WorkItemStatus.Succeeded, [last.Id] = WorkItemStatus.Failed });
    }

    private static WorkItem Succeeded(Instant at) => new()
    {
        Id = Guid.NewGuid(),
        Kind = WorkKind.Crawl,
        Payload = "{}",
        Status = WorkItemStatus.Succeeded,
        RequestedAt = at,
        UpdatedAt = at,
        FinishedAt = at,
    };
}
