using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Data;
using Anichron.Testing.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using NodaTime;

namespace Anichron.Core.Tests.Unit.Data.Repository;

public sealed class SeenDayWriterTests
{
    private static readonly LocalDate July14 = new(2026, 7, 14);

    private sealed class Library : IAsyncDisposable
    {
        private readonly Timeline timeline = new();

        public DbContextOptions<AnichronDbContext> Options { get; } = AnichronDbContexts.InMemoryOptions();
        public User Mira { get; } = new() { SecurityStamp = Guid.Empty, Id = Guid.NewGuid(), Username = "mira", Email = "mira@example.com" };
        public User Alice { get; } = new() { SecurityStamp = Guid.Empty, Id = Guid.NewGuid(), Username = "alice", Email = "alice@example.com" };

        public Instant Now => Instant.FromDateTimeOffset(timeline.Clock.GetUtcNow());

        public ValueTask DisposeAsync() => timeline.DisposeAsync();

        public void Advance(Duration by) => timeline.Clock.Advance(by.ToTimeSpan());

        public async Task SeedAsync(params SeenDay[] seen)
        {
            await using var db = new AnichronDbContext(Options);
            db.Users.AddRange(Mira, Alice);
            db.SeenDays.AddRange(seen);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        public Task MarkSeenAsync(User caller, LocalDate date, IInterceptor? interceptor = null)
            => MarkSeenAsync(caller, [date], interceptor);

        public async Task MarkSeenAsync(User caller, LocalDate[] dates, IInterceptor? interceptor = null)
        {
            var options = interceptor is null
                ? Options
                : new DbContextOptionsBuilder<AnichronDbContext>(Options).AddInterceptors(interceptor).Options;
            await using var db = new AnichronDbContext(options);
            var writer = new EfSeenDayWriter(db, timeline.Clock);
            foreach (var date in dates)
                await writer.MarkSeenAsync(caller.Id, date, TestContext.Current.CancellationToken);
        }

        public async Task<List<SeenDay>> StoredAsync()
        {
            await using var db = new AnichronDbContext(Options);
            return await db.SeenDays.ToListAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task MarkSeenAsync_FirstTime_StoresTheCallersDateAndWhen()
    {
        await using var library = new Library();
        await library.SeedAsync();

        await library.MarkSeenAsync(library.Mira, July14);

        var row = (await library.StoredAsync()).Should().ContainSingle().Which;
        row.UserId.Should().Be(library.Mira.Id);
        row.Date.Should().Be(July14);
        row.SeenAt.Should().Be(library.Now);
    }

    [Fact]
    public async Task MarkSeenAsync_AlreadySeen_KeepsTheFirstSeenAt()
    {
        await using var library = new Library();
        var first = library.Now;
        await library.SeedAsync(new SeenDay { UserId = library.Mira.Id, Date = July14, SeenAt = first });
        library.Advance(Duration.FromHours(3));

        await library.MarkSeenAsync(library.Mira, July14);

        (await library.StoredAsync()).Should().ContainSingle().Which.SeenAt.Should().Be(first);
    }

    [Fact]
    public async Task MarkSeenAsync_SameDateSeenByAnotherUser_StoresTheCallersOwnRow()
    {
        await using var library = new Library();
        await library.SeedAsync(new SeenDay { UserId = library.Alice.Id, Date = July14, SeenAt = library.Now });

        await library.MarkSeenAsync(library.Mira, July14);

        (await library.StoredAsync()).Select(row => (row.UserId, row.Date))
            .Should().BeEquivalentTo([(library.Alice.Id, July14), (library.Mira.Id, July14)]);
    }

    [Fact]
    public async Task MarkSeenAsync_SameUserOtherDate_StoresANewRow()
    {
        await using var library = new Library();
        await library.SeedAsync(new SeenDay { UserId = library.Mira.Id, Date = July14.PlusYears(-1), SeenAt = library.Now });

        await library.MarkSeenAsync(library.Mira, July14);

        (await library.StoredAsync()).Select(row => row.Date)
            .Should().BeEquivalentTo([July14.PlusYears(-1), July14]);
    }

    private sealed class ConcurrentFirstWrite(Library library, string constraintName) : SaveChangesInterceptor
    {
        private bool lost;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (lost)
                return result;

            lost = true;
            await using var other = new AnichronDbContext(library.Options);
            other.SeenDays.Add(new SeenDay { UserId = library.Mira.Id, Date = July14, SeenAt = Instant.FromUtc(2026, 7, 14, 6, 0) });
            await other.SaveChangesAsync(cancellationToken);
            throw DatabaseErrors.UniqueViolation(constraintName);
        }
    }

    [Fact]
    public async Task MarkSeenAsync_LosingTheFirstWriteRace_KeepsTheWinnersRow()
    {
        await using var library = new Library();
        await library.SeedAsync();

        await library.MarkSeenAsync(library.Mira, July14, new ConcurrentFirstWrite(library, SeenDayKeyNames.OnePerUserAndDate));

        (await library.StoredAsync()).Should().ContainSingle()
            .Which.SeenAt.Should().Be(Instant.FromUtc(2026, 7, 14, 6, 0));
    }

    [Fact]
    public async Task MarkSeenAsync_AfterLosingTheRace_TheSameContextMarksAnotherDate()
    {
        await using var library = new Library();
        await library.SeedAsync();
        var race = new ConcurrentFirstWrite(library, SeenDayKeyNames.OnePerUserAndDate);

        await library.MarkSeenAsync(library.Mira, [July14, July14.PlusDays(1)], race);

        (await library.StoredAsync()).Select(row => row.Date).Should().BeEquivalentTo([July14, July14.PlusDays(1)]);
    }

    [Fact]
    public async Task MarkSeenAsync_UniqueViolationOfAnotherConstraint_Throws()
    {
        await using var library = new Library();
        await library.SeedAsync();

        var mark = () => library.MarkSeenAsync(library.Mira, July14, new ConcurrentFirstWrite(library, "ix_some_other_index"));

        await mark.Should().ThrowAsync<DbUpdateException>();
    }
}
