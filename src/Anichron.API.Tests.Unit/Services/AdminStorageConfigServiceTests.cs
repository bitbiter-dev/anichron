using Anichron.API.Services;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using Anichron.Testing.Data;
using Microsoft.EntityFrameworkCore;
using NSubstitute.ExceptionExtensions;

namespace Anichron.API.Tests.Unit.Services;

public sealed class AdminStorageConfigServiceTests
{
    private sealed class TestFixture
    {
        public IUserRepository Users { get; } = Substitute.For<IUserRepository>();
        public IUserStorageConfigRepository StorageConfigs { get; } = Substitute.For<IUserStorageConfigRepository>();
        public IGuidFactory GuidFactory { get; } = Substitute.For<IGuidFactory>();
        public IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();
        public IWorkItemReader Items { get; } = Substitute.For<IWorkItemReader>();
        public IWorkQueue Queue { get; } = Substitute.For<IWorkQueue>();

        public AdminStorageConfigService CreateTestee() => new(Users, StorageConfigs, Items, Queue, GuidFactory, UnitOfWork);
    }

    private static readonly Guid AdminId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    // ==========================================================================
    // AddAsync
    // ==========================================================================

    [Fact]
    public async Task AddAsync_NullRootPath_ThrowsArgumentNullException()
    {
        var act = () => new TestFixture().CreateTestee().AddAsync(Guid.NewGuid(), null!, AdminId, CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentNullException>();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("data/originals/mira")]
    public async Task AddAsync_BlankOrRelativeRootPath_ReturnsPathInvalid(string rootPath)
    {
        var fixture = new TestFixture();

        var result = await fixture.CreateTestee().AddAsync(Guid.NewGuid(), rootPath, AdminId, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error().Should().Be(new PathInvalid());
        await fixture.Users.DidNotReceive().FindByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        fixture.StorageConfigs.DidNotReceive().Add(Arg.Any<UserStorageConfig>());
    }

    [Theory]
    [InlineData("/volume1/homes/Mira/Photos")]
    [InlineData("/data/originals")]
    [InlineData("/data")]
    [InlineData("/data/originals2/mira")]
    public async Task AddAsync_PathOutsideOriginalsRoot_ReturnsPathInvalidAsync(string rootPath)
    {
        var fixture = new TestFixture();

        var result = await fixture.CreateTestee().AddAsync(Guid.NewGuid(), rootPath, AdminId, CancellationToken.None);

        result.Error().Should().Be(new PathInvalid());
        fixture.StorageConfigs.DidNotReceive().Add(Arg.Any<UserStorageConfig>());
    }

    [Theory]
    [InlineData("/data/originals/mira/2024", "/data/originals/mira")]
    [InlineData("/data/originals/mira", "/data/originals/mira/2024")]
    public async Task AddAsync_PathNestedWithExistingConfig_ReturnsPathOverlapsAsync(string existing, string rootPath)
    {
        var fixture = new TestFixture();
        var userId = Guid.NewGuid();
        fixture.Users.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(new User { Id = userId });
        fixture.StorageConfigs.GetAllRootPathsAsync(Arg.Any<CancellationToken>()).Returns([existing]);

        var result = await fixture.CreateTestee().AddAsync(userId, rootPath, AdminId, CancellationToken.None);

        result.Error().Should().Be(new PathOverlaps());
        fixture.StorageConfigs.DidNotReceive().Add(Arg.Any<UserStorageConfig>());
        await fixture.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddAsync_SiblingSharingANamePrefix_AddsConfigAsync()
    {
        var fixture = new TestFixture();
        var userId = Guid.NewGuid();
        fixture.Users.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(new User { Id = userId });
        fixture.StorageConfigs.GetAllRootPathsAsync(Arg.Any<CancellationToken>()).Returns(["/data/originals/mira"]);

        var result = await fixture.CreateTestee().AddAsync(userId, "/data/originals/mira2", AdminId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task AddAsync_UserNotFound_ReturnsUserNotFound()
    {
        var fixture = new TestFixture();
        var userId = Guid.NewGuid();
        fixture.Users.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns((User?)null);

        var result = await fixture.CreateTestee().AddAsync(userId, "/data/originals/photos", AdminId, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error().Should().Be(new UserNotFound());
        fixture.StorageConfigs.DidNotReceive().Add(Arg.Any<UserStorageConfig>());
        await fixture.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddAsync_PathAlreadyAssigned_ReturnsPathAlreadyAssigned()
    {
        var fixture = new TestFixture();
        var userId = Guid.NewGuid();
        fixture.Users.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(new User { Id = userId });
        fixture.StorageConfigs.GetAllRootPathsAsync(Arg.Any<CancellationToken>())
            .Returns(["/data/originals/photos"]);

        var result = await fixture.CreateTestee().AddAsync(userId, "/data/originals/photos", AdminId, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error().Should().Be(new PathAlreadyAssigned());
        fixture.StorageConfigs.DidNotReceive().Add(Arg.Any<UserStorageConfig>());
        await fixture.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddAsync_ValidInput_AddsConfigAndSaves()
    {
        var fixture = new TestFixture();
        var userId = Guid.NewGuid();
        var configId = Guid.NewGuid();
        fixture.Users.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(new User { Id = userId });
        fixture.GuidFactory.NewGuid().Returns(configId);

        var result = await fixture.CreateTestee().AddAsync(userId, "/data/originals/photos", AdminId, CancellationToken.None);

        result.IsSuccess.Should().BeTrue();
        result.Value().Id.Should().Be(configId);
        result.Value().UserId.Should().Be(userId);
        result.Value().RootPath.Should().Be("/data/originals/photos");
        result.Value().IsDisabled.Should().BeFalse();
        fixture.StorageConfigs.Received(1).Add(Arg.Is<UserStorageConfig>(c => c.Id == configId));
        Received.InOrder(() =>
        {
            _ = fixture.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
            _ = fixture.Queue.EnqueueAsync(new CrawlPayload(configId), AdminId, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task AddAsync_NonCanonicalPath_ChecksAndStoresCanonicalFormAsync()
    {
        var fixture = new TestFixture();
        var userId = Guid.NewGuid();
        fixture.Users.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(new User { Id = userId });
        fixture.StorageConfigs.GetAllRootPathsAsync(Arg.Any<CancellationToken>())
            .Returns(["/data/originals/photos"]);

        var result = await fixture.CreateTestee().AddAsync(userId, "/data//originals/photos/", AdminId, CancellationToken.None);

        result.Error().Should().Be(new PathAlreadyAssigned());
        fixture.StorageConfigs.DidNotReceive().Add(Arg.Any<UserStorageConfig>());
    }

    [Fact]
    public async Task AddAsync_ValidInput_StoresCanonicalRootPathAsync()
    {
        var fixture = new TestFixture();
        var userId = Guid.NewGuid();
        fixture.Users.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(new User { Id = userId });

        var result = await fixture.CreateTestee().AddAsync(userId, "/data/originals/photos/", AdminId, CancellationToken.None);

        result.Value().RootPath.Should().Be("/data/originals/photos");
    }

    [Fact]
    public async Task AddAsync_ConcurrentRootPathInsert_ReturnsPathAlreadyAssignedAsync()
    {
        var fixture = new TestFixture();
        var userId = Guid.NewGuid();
        fixture.Users.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(new User { Id = userId });
        fixture.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(DatabaseErrors.UniqueViolation(StorageConfigIndexNames.RootPathUnique));

        var result = await fixture.CreateTestee().AddAsync(userId, "/data/originals/photos", AdminId, CancellationToken.None);

        result.IsSuccess.Should().BeFalse();
        result.Error().Should().Be(new PathAlreadyAssigned());
        fixture.Queue.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task AddAsync_OtherUniqueViolation_RethrowsAsync()
    {
        var fixture = new TestFixture();
        var userId = Guid.NewGuid();
        fixture.Users.FindByIdAsync(userId, Arg.Any<CancellationToken>()).Returns(new User { Id = userId });
        fixture.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(DatabaseErrors.UniqueViolation("some_other_index"));

        var act = () => fixture.CreateTestee().AddAsync(userId, "/data/originals/photos", AdminId, CancellationToken.None);

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    // ==========================================================================
    // EnableAsync
    // ==========================================================================

    private static readonly Guid ConfigId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    private static UserStorageConfig Config(bool isDisabled = true, bool isRemoving = false)
        => new() { Id = ConfigId, UserId = Guid.NewGuid(), RootPath = "/data/originals/mira", IsDisabled = isDisabled, IsRemoving = isRemoving };

    private static TestFixture Holding(UserStorageConfig? config, bool running = false)
    {
        var fixture = new TestFixture();
        fixture.StorageConfigs.FindByIdAsync(ConfigId, Arg.Any<CancellationToken>()).Returns(config);
        fixture.Items.RunningByConfigAsync(Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.SequenceEqual(new[] { ConfigId })), Arg.Any<CancellationToken>())
            .Returns(running ? new Dictionary<Guid, Guid> { [ConfigId] = Guid.NewGuid() } : []);
        return fixture;
    }

    [Fact]
    public async Task EnableAsync_UnknownConfig_IsNotFoundAsync()
    {
        var fixture = Holding(null);

        (await fixture.CreateTestee().EnableAsync(ConfigId, AdminId, CancellationToken.None)).Should().Be(EnableOutcome.NotFound);
        fixture.Queue.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task EnableAsync_DisabledConfig_EnablesItAndQueuesACrawlAfterSavingAsync()
    {
        var config = Config();
        var fixture = Holding(config);

        var outcome = await fixture.CreateTestee().EnableAsync(ConfigId, AdminId, CancellationToken.None);

        outcome.Should().Be(EnableOutcome.Enabled);
        config.IsDisabled.Should().BeFalse();
        Received.InOrder(() =>
        {
            _ = fixture.UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>());
            _ = fixture.Queue.EnqueueAsync(new CrawlPayload(ConfigId), AdminId, Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task EnableAsync_ConfigAlreadyEnabled_ChangesNothingAndQueuesNothingAsync()
    {
        var fixture = Holding(Config(isDisabled: false), running: true);

        var outcome = await fixture.CreateTestee().EnableAsync(ConfigId, AdminId, CancellationToken.None);

        outcome.Should().Be(EnableOutcome.Enabled);
        await fixture.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        fixture.Queue.ReceivedCalls().Should().BeEmpty();
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task EnableAsync_StoppingConfig_IsRefusedAndStaysDisabledAsync(bool isRemoving, bool running)
    {
        var config = Config(isRemoving: isRemoving);
        var fixture = Holding(config, running);

        var outcome = await fixture.CreateTestee().EnableAsync(ConfigId, AdminId, CancellationToken.None);

        outcome.Should().Be(EnableOutcome.Refused);
        config.IsDisabled.Should().BeTrue();
        await fixture.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        fixture.Queue.ReceivedCalls().Should().BeEmpty();
    }
}
