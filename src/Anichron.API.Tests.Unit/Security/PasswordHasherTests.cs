using Anichron.API.Security;
using Anichron.API.Settings;
using System.Text;

namespace Anichron.API.Tests.Unit.Security;

public sealed class PasswordHasherTests
{
    // Argon2id("password", salt=all-zeros-16-bytes) with production parameters
    // (Parallelism=4, Iterations=3, MemoryKiB=65536, HashLength=32)
    // Combined Base64(salt‖hash) = 48 bytes → 64 Base64 chars (no padding)
    private const string KnownPasswordHash = "AAAAAAAAAAAAAAAAAAAAAACx7tm+5twGQaUHcX23a2Ug7IduzmzRCSXkOHW1Q1de";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static async Task<IPasswordHashing> ReservedAsync(Func<byte[], byte[], byte[]>? argon2 = null)
    {
        var hasher = argon2 is null ? new Argon2PasswordHasher() : new Argon2PasswordHasher(argon2);
        return await hasher.ReserveAsync(Ct);
    }

    [Fact]
    public async Task Hash_ValidPassword_ReturnsBase64StringOfExpectedLength()
    {
        using var testee = await ReservedAsync();

        var result = testee.Hash("password");

        result.Length.Should().Be(64);
    }

    [Fact]
    public async Task Hash_ThenVerify_RoundTrips()
    {
        using var testee = await ReservedAsync();

        var hash = testee.Hash("password");

        testee.Verify("password", hash).Should().BeTrue();
        testee.Verify("Password", hash).Should().BeFalse();
    }

    [Fact]
    public async Task Hash_SamePasswordTwice_UsesAFreshSaltEachTime()
    {
        using var testee = await ReservedAsync();

        testee.Hash("password").Should().NotBe(testee.Hash("password"));
    }

    [Fact]
    public async Task Verify_CorrectPassword_ReturnsTrue()
    {
        using var testee = await ReservedAsync();

        var result = testee.Verify("password", KnownPasswordHash);

        result.Should().BeTrue();
    }

    [Theory]
    [InlineData("wrongpassword")]
    [InlineData("Password")]
    public async Task Verify_WrongPassword_ReturnsFalse(string password)
    {
        using var testee = await ReservedAsync();

        var result = testee.Verify(password, KnownPasswordHash);

        result.Should().BeFalse();
    }

    [Fact]
    public async Task Verify_InvalidBase64StoredHash_ThrowsFormatException()
    {
        using var testee = await ReservedAsync();

        var act = () => testee.Verify("password", "not-valid-base64!!!");

        act.Should().Throw<FormatException>();
    }

    [Fact]
    public async Task Verify_TruncatedStoredHash_ThrowsException()
    {
        using var testee = await ReservedAsync();

        var act = () => testee.Verify("password", "AA==");

        act.Should().Throw<Exception>();
    }

    [Fact]
    public async Task Hash_SamePassword_ProducesDifferentHashes()
    {
        using var testee = await ReservedAsync();

        var hash1 = testee.Hash("password");
        var hash2 = testee.Hash("password");

        hash1.Should().NotBe(hash2);
    }

    [Fact]
    public async Task Verify_TamperedStoredHash_ReturnsFalse()
    {
        using var testee = await ReservedAsync();

        var result = testee.Verify("password", "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA");

        result.Should().BeFalse();
    }

    // ==========================================================================
    // Equal work for a user that does not exist — issue #173
    //
    // A null storedHash means "no such account". Verifying it costs the same Argon2 pass as
    // verifying a real one, so this method leaks nothing about account existence.
    //
    // ⚠️ That is a claim about the HASHER, not about login. AuthService.LoginAsync still writes
    // a failed-attempt record for a known user and skips it for an unknown one, so end-to-end
    // login timing remains distinguishable. Scoped deliberately — overstating it here is how the
    // residual leak gets forgotten.
    //
    // The hasher owns the invariant because it owns the cost. It previously lived in an
    // AuthService field initializer, which — AuthService being registered Scoped — spent 64 MiB
    // and three Argon2 passes on *every request that resolved IAuthService*, including /refresh
    // and /logout, which never read the value.
    // ==========================================================================

    [Fact]
    public async Task Verify_NullStoredHash_ReturnsFalse()
    {
        using var testee = await ReservedAsync();

        var result = testee.Verify("password", null);

        result.Should().BeFalse();
    }

    [Fact]
    public async Task Verify_NullStoredHash_RunsOneArgon2PassOnTheGivenPasswordWithAFullSalt()
    {
        var passes = new List<(string Password, int SaltLength)>();
        using var testee = await ReservedAsync((password, salt) =>
        {
            passes.Add((Encoding.UTF8.GetString(password), salt.Length));
            return new byte[AppDefaults.Argon2.HashLength];
        });

        testee.Verify("password", null);

        passes.Should().Equal(("password", AppDefaults.Argon2.SaltLength));
    }

    // ==========================================================================
    // The hashing bound: a few hashes at once, a bounded queue behind them, then busy
    // ==========================================================================

    private static Task<IPasswordHashing> PendingAsync(Argon2PasswordHasher hasher) => hasher.ReserveAsync(Ct).AsTask();

    private static async Task<List<IPasswordHashing>> HoldEveryPermitAsync(Argon2PasswordHasher hasher)
    {
        var held = new List<IPasswordHashing>();
        for (var i = 0; i < 4; i++)
            held.Add(await hasher.ReserveAsync(Ct));
        return held;
    }

    [Fact]
    public void ReserveAsync_FourAtOnce_AreEachGranted()
    {
        using var hasher = new Argon2PasswordHasher();

        var reserved = Enumerable.Range(0, 4).Select(_ => PendingAsync(hasher)).ToList();

        reserved.Should().AllSatisfy(reservation => reservation.IsCompletedSuccessfully.Should().BeTrue());
    }

    [Fact]
    public async Task ReserveAsync_PastThePermits_QueuesSixteenAsync()
    {
        using var hasher = new Argon2PasswordHasher();
        await HoldEveryPermitAsync(hasher);

        var queued = Enumerable.Range(0, 16).Select(_ => PendingAsync(hasher)).ToList();

        queued.Should().AllSatisfy(reservation => reservation.IsCompleted.Should().BeFalse());
    }

    [Fact]
    public async Task ReserveAsync_PastTheQueue_IsBusyAtOnceAndLeavesTheQueueWaitingAsync()
    {
        using var hasher = new Argon2PasswordHasher();
        await HoldEveryPermitAsync(hasher);
        var queued = Enumerable.Range(0, 16).Select(_ => PendingAsync(hasher)).ToList();

        var refused = PendingAsync(hasher);

        Assert.Multiple(() =>
        {
            refused.Exception?.InnerException.Should().BeOfType<PasswordHashingBusyException>();
            refused.IsFaulted.Should().BeTrue();
            queued.Should().AllSatisfy(reservation => reservation.IsCompleted.Should().BeFalse());
        });
    }

    [Fact]
    public async Task Dispose_AHeldReservation_MakesRoomInTheQueueAsync()
    {
        using var hasher = new Argon2PasswordHasher();
        var held = await HoldEveryPermitAsync(hasher);
        _ = Enumerable.Range(0, 16).Select(_ => PendingAsync(hasher)).ToList();

        held[0].Dispose();
        var queued = PendingAsync(hasher);
        var refused = PendingAsync(hasher);

        Assert.Multiple(() =>
        {
            queued.IsCompleted.Should().BeFalse();
            refused.IsFaulted.Should().BeTrue();
        });
    }
}
