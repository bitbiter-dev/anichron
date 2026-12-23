using Anichron.API.Security;
using Anichron.API.Services;
using Anichron.API.Settings;
using Anichron.API.Tests.Unit.Security;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Testing.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using Npgsql;

namespace Anichron.API.Tests.Unit.Services;

public sealed class BootstrapSeederTests
{
    private static readonly Guid AdminId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly Guid AdminStamp = Guid.Parse("57a30000-0000-0000-0000-000000000001");

    private sealed class TestFixture
    {
        public IUserRepository Users { get; } = Substitute.For<IUserRepository>();
        public IUnitOfWork UnitOfWork { get; } = Substitute.For<IUnitOfWork>();
        private readonly IGuidFactory _guidFactory = Substitute.For<IGuidFactory>();
        public IPasswordHasher PasswordHasher { get; } = new Argon2PasswordHasher();
        private readonly IConfiguration _configuration = Substitute.For<IConfiguration>();
        public FakeLogger<BootstrapSeeder> Logger { get; } = new();

        public TestFixture()
        {
            _guidFactory.NewGuid().Returns(AdminId, AdminStamp);
            _configuration[Arg.Any<string>()].Returns((string?)null);
        }

        public TestFixture WithUsersExist()
        {
            Users.AnyAsync(Arg.Any<CancellationToken>()).Returns(true);
            return this;
        }

        public TestFixture WithConfig(string key, string value)
        {
            _configuration[key].Returns(value);
            return this;
        }

        public TestFixture WithSaveChangesThrows(Exception exception)
        {
            UnitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
                .Returns(Task.FromException<int>(exception));
            return this;
        }

        public TestFixture CaptureAddedUser(Action<User> capture)
        {
            Users.When(u => u.Add(Arg.Any<User>())).Do(call => capture(call.Arg<User>()));
            return this;
        }

        public BootstrapSeeder CreateTestee() => new(
            Users, UnitOfWork, _guidFactory, PasswordHasher, _configuration, Logger);
    }

    // ==========================================================================
    // SeedAsync
    // ==========================================================================

    [Fact]
    public async Task SeedAsync_UsersAlreadyExist_ReturnsWithoutCreatingAdmin()
    {
        var fixture = new TestFixture().WithUsersExist();
        var testee = fixture.CreateTestee();

        await testee.SeedAsync(CancellationToken.None);

        fixture.Users.DidNotReceive().Add(Arg.Any<User>());
        await fixture.UnitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeedAsync_NoUsers_AddsAdminAndSavesChanges()
    {
        var fixture = new TestFixture();
        var testee = fixture.CreateTestee();

        await testee.SeedAsync(CancellationToken.None);

        fixture.Users.Received(1).Add(Arg.Any<User>());
        await fixture.UnitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SeedAsync_NoUsers_AddsTheAdminWithANewSecurityStamp()
    {
        User? captured = null;
        var fixture = new TestFixture().CaptureAddedUser(u => captured = u);

        await fixture.CreateTestee().SeedAsync(CancellationToken.None);

        captured!.Id.Should().Be(AdminId);
        captured.SecurityStamp.Should().Be(AdminStamp);
    }

    [Fact]
    public async Task SeedAsync_NoUsers_LogsTheDefaultAdminsPassphraseWhichVerifiesAgainstItsHash()
    {
        User? captured = null;
        var fixture = new TestFixture().CaptureAddedUser(u => captured = u);
        var testee = fixture.CreateTestee();

        await testee.SeedAsync(CancellationToken.None);

        var record = fixture.Logger.Collector.GetSnapshot().Should().ContainSingle(r => r.Level == LogLevel.Warning
            && r.Message.StartsWith("Temporary password for admin 'admin': ", StringComparison.Ordinal)).Which;
        var passphrase = record.GetStructuredStateValue("TemporaryPassword")!;
        var verifies = await fixture.PasswordHasher.VerifiesAsync(passphrase, captured!.PasswordHash);
        Assert.Multiple(() =>
        {
            captured.Username.Should().Be("admin");
            passphrase.ShouldBeThreeListedWords();
            verifies.Should().BeTrue();
            record.Message.Should().Contain(passphrase).And.Contain("changed at first sign-in");
        });
    }

    [Fact]
    public async Task SeedAsync_NoUsers_UsesConfiguredUsername()
    {
        User? captured = null;
        var fixture = new TestFixture()
            .WithConfig("BOOTSTRAP_ADMIN_USERNAME", "superadmin")
            .CaptureAddedUser(u => captured = u);
        var testee = fixture.CreateTestee();

        await testee.SeedAsync(CancellationToken.None);

        captured!.Username.Should().Be("superadmin");
        fixture.Logger.Collector.GetSnapshot().Should()
            .ContainSingle(r => r.Message.StartsWith("Temporary password for admin 'superadmin': ", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SeedAsync_UsersAlreadyExist_LogsNoPassphrase()
    {
        var fixture = new TestFixture().WithUsersExist();

        await fixture.CreateTestee().SeedAsync(CancellationToken.None);

        fixture.Logger.Collector.Count.Should().Be(0);
    }

    [Fact]
    public async Task SeedAsync_NoUsers_NormalizesConfiguredUsername()
    {
        User? captured = null;
        var fixture = new TestFixture()
            .WithConfig("BOOTSTRAP_ADMIN_USERNAME", "  SUPERADMIN  ")
            .CaptureAddedUser(u => captured = u);
        var testee = fixture.CreateTestee();

        await testee.SeedAsync(CancellationToken.None);

        captured!.Username.Should().Be("superadmin");
    }

    [Fact]
    public async Task SeedAsync_NoUsers_SetsAdminPropertiesCorrectly()
    {
        User? captured = null;
        var fixture = new TestFixture().CaptureAddedUser(u => captured = u);
        var testee = fixture.CreateTestee();

        await testee.SeedAsync(CancellationToken.None);

        Assert.Multiple(() =>
        {
            captured!.Id.Should().Be(Guid.Parse("00000000-0000-0000-0000-000000000001"));
            captured.Email.Should().Be(AppDefaults.Startup.AdminDefaultMail);
            captured.IsAdmin.Should().BeTrue();
            captured.MustChangePassword.Should().BeTrue();
        });
    }

    [Fact]
    public async Task SeedAsync_EmptyStringUsernameConfig_UsesDefaultUsername()
    {
        User? captured = null;
        var fixture = new TestFixture()
            .WithConfig("BOOTSTRAP_ADMIN_USERNAME", string.Empty)
            .CaptureAddedUser(u => captured = u);
        var testee = fixture.CreateTestee();

        await testee.SeedAsync(CancellationToken.None);

        captured!.Username.Should().Be(AppDefaults.Startup.AdminDefaultUsername);
    }

    [Fact]
    public async Task SeedAsync_WhitespaceUsernameConfig_UsesDefaultUsername()
    {
        User? captured = null;
        var fixture = new TestFixture()
            .WithConfig("BOOTSTRAP_ADMIN_USERNAME", "   ")
            .CaptureAddedUser(u => captured = u);
        var testee = fixture.CreateTestee();

        await testee.SeedAsync(CancellationToken.None);

        captured!.Username.Should().Be(AppDefaults.Startup.AdminDefaultUsername);
    }

    [Fact]
    public async Task SeedAsync_ConcurrentSeed_SwallowsUniqueViolationAndLogsNoPassphrase()
    {
        var fixture = new TestFixture().WithSaveChangesThrows(DatabaseErrors.UniqueViolation());
        var testee = fixture.CreateTestee();

        var act = async () => await testee.SeedAsync(CancellationToken.None);

        await act.Should().NotThrowAsync();
        fixture.Logger.Collector.GetSnapshot().Should().NotContain(r => r.Message.Contains("Temporary password", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SeedAsync_OtherDbException_Propagates()
    {
        var fixture = new TestFixture().WithSaveChangesThrows(DatabaseErrors.Violation(PostgresErrorCodes.IntegrityConstraintViolation));
        var testee = fixture.CreateTestee();

        var act = async () => await testee.SeedAsync(CancellationToken.None);

        await act.Should().ThrowAsync<DbUpdateException>();
        fixture.Logger.Collector.GetSnapshot().Should().NotContain(r => r.Message.Contains("Temporary password", StringComparison.Ordinal));
    }
}
