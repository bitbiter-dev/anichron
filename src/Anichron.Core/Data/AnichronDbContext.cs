using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace Anichron.Core.Data;

public class AnichronDbContext(DbContextOptions<AnichronDbContext> options) : DbContext(options), IUnitOfWork
{
    public DbSet<User> Users => Set<User>();
    public DbSet<UserStorageConfig> StorageConfigs => Set<UserStorageConfig>();
    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
    public DbSet<Metadata> Metadata => Set<Metadata>();
    public DbSet<ProxyFile> ProxyFiles => Set<ProxyFile>();
    public DbSet<Burst> Bursts => Set<Burst>();
    public DbSet<BurstCheck> BurstChecks => Set<BurstCheck>();
    public DbSet<AssetInteraction> Interactions => Set<AssetInteraction>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Invite> Invites => Set<Invite>();
    public DbSet<WorkItem> WorkItems => Set<WorkItem>();
    public DbSet<ProxyOrphan> ProxyOrphans => Set<ProxyOrphan>();
    public DbSet<IngestionFailure> IngestionFailures => Set<IngestionFailure>();
    public DbSet<WorkerPresence> WorkerPresences => Set<WorkerPresence>();
    public DbSet<SeenDay> SeenDays => Set<SeenDay>();
    public DbSet<WorkScheduleInterval> WorkScheduleIntervals => Set<WorkScheduleInterval>();
    public DbSet<SignInFailure> SignInFailures => Set<SignInFailure>();
    public DbSet<LibraryVisit> LibraryVisits => Set<LibraryVisit>();

    public void DiscardTracked() => ChangeTracker.Clear();

    // Stryker disable all
    public async Task ExecuteInTransactionAsync(Func<Task> action, CancellationToken ct = default)
    {
        await using var tx = await Database.BeginTransactionAsync(ct);
        await action();
        await tx.CommitAsync(ct);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Stryker disable once Statement
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AnichronDbContext).Assembly);
    }
}
