using Anichron.API.Security;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace Anichron.API.Services;

public sealed record AuthTokens(string AccessToken, string RefreshToken, TimeSpan AccessTokenLifetime, User User);
public sealed record AdminCreatedUser(Guid Id, string Username, string Email, bool IsAdmin, string TemporaryPassword);

public interface IAuthService
{
    Task<ServiceResult<AuthTokens, IRegisterError>> RegisterAsync(string username, string email, string password, string inviteToken, CancellationToken ct);
    Task<ServiceResult<AuthTokens, ILoginError>> LoginAsync(string usernameOrEmail, string password, CancellationToken ct);
    Task<ServiceResult<AuthTokens, IRefreshError>> RefreshAsync(string rawToken, CancellationToken ct);

    /// <summary>
    /// Refuses every access token the user holds and ends the session of <paramref name="rawToken"/>: a rotated token
    /// ends the session that replaced it, or every session.
    /// </summary>
    /// <param name="userId">The signed-in user.</param>
    /// <param name="rawToken">The session's refresh token, when the client sent one.</param>
    /// <param name="ct">Cancels the sign-out.</param>
    Task SignOutAsync(Guid userId, string? rawToken, CancellationToken ct);

    /// <summary>Changes the password and starts a new session, ending every other.</summary>
    /// <param name="token">The access token the request carried.</param>
    /// <param name="currentPassword">The password to check.</param>
    /// <param name="newPassword">The password to set.</param>
    /// <param name="ct">Cancels the change.</param>
    Task<ServiceResult<AuthTokens, IChangePasswordError>> ChangePasswordAsync(AccessToken token, string currentPassword, string newPassword, CancellationToken ct);
    Task<ServiceResult<AdminCreatedUser, IAdminCreateUserError>> AdminCreateUserAsync(string username, string email, bool isAdmin, CancellationToken ct);
}

public sealed class AuthService(
    IUserRepository users,
    IInviteRepository invites,
    IUnitOfWork unitOfWork,
    IClock clock,
    IGuidFactory guidFactory,
    IPasswordHasher passwordHasher,
    IRegistrationValidator validator,
    ITokenService tokenService,
    IRefreshTokenRepository refreshTokens,
    ISignInFailures signInFailures,
    ILoginResponseFloor responseFloor)
    : IAuthService
{
    public async Task<ServiceResult<AuthTokens, IRegisterError>> RegisterAsync(string username, string email, string password, string inviteToken, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(username);
        ArgumentNullException.ThrowIfNull(email);
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(inviteToken);

        var now = clock.GetCurrentInstant();
        var invite = await invites.FindValidByHashAsync(HashInviteToken(inviteToken), now, ct);
        if (invite is null)
            return new InviteTokenInvalid();

        var normalizedUsername = IdentityNormalizer.Normalize(username);
        var normalizedEmail = IdentityNormalizer.Normalize(email);

        var error = await validator.ValidateAsync(normalizedUsername, normalizedEmail, password, ct);
        if (error is not null)
            return ServiceResult.Fail<AuthTokens, IRegisterError>(error);

        if (await users.AnyByUsernameAsync(normalizedUsername, ct))
            return new UsernameTaken();

        if (await users.AnyByEmailAsync(normalizedEmail, ct))
            return new EmailTaken();

        string passwordHash;
        using (var hashing = await passwordHasher.ReserveAsync(ct))
            passwordHash = hashing.Hash(password);

        var user = new User
        {
            Id = guidFactory.NewGuid(),
            Username = normalizedUsername,
            Email = normalizedEmail,
            PasswordHash = passwordHash,
            SecurityStamp = guidFactory.NewGuid(),
        };

        users.Add(user);
        invite.UsedAt = now;
        invite.UsedByUserId = user.Id;

        var tokens = await tokenService.IssueAsync(user, ct);

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
            return tokens;
        }
        catch (DbUpdateConcurrencyException)
        {
            return new InviteTokenInvalid();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" } postgresException)
        {
            return ServiceResult.Fail<AuthTokens, IRegisterError>(DetectConstraintError(postgresException));
        }
    }

    internal static string HashInviteToken(string rawToken)
        => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(rawToken)));

    public async Task<ServiceResult<AuthTokens, ILoginError>> LoginAsync(string usernameOrEmail, string password, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(usernameOrEmail);
        ArgumentNullException.ThrowIfNull(password);

        var startedAt = responseFloor.Start();
        var result = await AuthenticateAsync(usernameOrEmail, password, ct);
        if (!result.IsSuccess)
            await responseFloor.PadAsync(startedAt, ct);

        return result;
    }

    private async Task<ServiceResult<AuthTokens, ILoginError>> AuthenticateAsync(string usernameOrEmail, string password, CancellationToken ct)
    {
        var name = IdentityNormalizer.Normalize(usernameOrEmail);
        var now = clock.GetCurrentInstant();
        SignInFailureCount counted;
        User? user;
        bool passwordValid;
        using (var hashing = await passwordHasher.ReserveAsync(ct))
        {
            counted = await signInFailures.RecordAsync(name, now, ct);
            if (!SignInPolicy.Checks(counted))
                return ServiceResult.Fail<AuthTokens, ILoginError>(WrongSignIn(counted, now));

            user = await users.FindByCredentialAsync(name, ct);

            // A null hash means "no such account", and the hasher spends a full Argon2 pass on it
            // rather than short-circuiting. That removes the hashing asymmetry; this call site's only
            // job is not to defeat it by branching before the call.
            passwordValid = hashing.Verify(password, user?.PasswordHash);
        }

        if (user is null || !passwordValid)
            return ServiceResult.Fail<AuthTokens, ILoginError>(WrongSignIn(counted, now));

        var verifiedHash = user.PasswordHash;
        return await users.ChangeAccountAsync(user.Id, async (locked, _) =>
        {
            if (locked is null || locked.PasswordHash != verifiedHash)
                return ServiceResult.Fail<AuthTokens, ILoginError>(WrongSignIn(counted, now));

            if (locked.IsDisabled)
                return new AccountDisabled();

            await signInFailures.ClearAsync([name], ct);
            return await tokenService.IssueAsync(locked, ct);
        }, ct);
    }

    public Task<ServiceResult<AuthTokens, IRefreshError>> RefreshAsync(string rawToken, CancellationToken ct)
        => tokenService.RefreshAsync(rawToken, ct);

    public Task SignOutAsync(Guid userId, string? rawToken, CancellationToken ct)
        => users.ChangeAccountAsync(userId, async (user, renew) =>
        {
            if (user is not null)
                renew(guidFactory.NewGuid());
            if (rawToken is not null)
                await tokenService.RevokeAsync(userId, rawToken, ct);
            return user;
        }, ct);

    public async Task<ServiceResult<AuthTokens, IChangePasswordError>> ChangePasswordAsync(AccessToken token, string currentPassword, string newPassword, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(token);
        ArgumentNullException.ThrowIfNull(currentPassword);
        ArgumentNullException.ThrowIfNull(newPassword);

        var loaded = await users.FindByIdAsync(token.UserId, ct);
        if (loaded is null)
            return new CurrentPasswordWrong();

        var now = clock.GetCurrentInstant();
        SignInFailureCount counted;
        bool currentValid;
        using (var hashing = await passwordHasher.ReserveAsync(ct))
        {
            counted = await signInFailures.RecordAsync(loaded.Username, now, ct);
            if (!SignInPolicy.Checks(counted))
                return ServiceResult.Fail<AuthTokens, IChangePasswordError>(WrongCurrentPassword(counted, now));

            currentValid = hashing.Verify(currentPassword, loaded.PasswordHash);
        }

        if (!currentValid)
            return ServiceResult.Fail<AuthTokens, IChangePasswordError>(WrongCurrentPassword(counted, now));

        if (loaded.IsDisabled)
            return new AccountDisabled();

        if (loaded.SecurityStamp != token.Stamp)
            return new AccessTokenStale();

        await signInFailures.ClearAsync([loaded.Username], ct);

        if (newPassword == currentPassword)
            return new PasswordUnchanged();

        var rejected = await validator.ValidatePasswordAsync(newPassword, ct);
        if (rejected is not null)
            return rejected;

        string newHash;
        using (var hashing = await passwordHasher.ReserveAsync(ct))
            newHash = hashing.Hash(newPassword);
        return await users.ChangeAccountAsync<ServiceResult<AuthTokens, IChangePasswordError>>(token.UserId, async (user, renew) =>
        {
            if (user is null || user.SecurityStamp != token.Stamp)
                return new AccessTokenStale();

            user.PasswordHash = newHash;
            user.MustChangePassword = false;
            renew(guidFactory.NewGuid());
            await refreshTokens.RevokeAllActiveByUserIdAsync(user.Id, clock.GetCurrentInstant(), ct);
            return await tokenService.IssueAsync(user, ct);
        }, ct);
    }

    private static ILoginError WrongSignIn(SignInFailureCount counted, Instant now)
        => SignInPolicy.Answer<ILoginError>(counted, now, left => new InvalidCredentials(left), cooldown => cooldown);

    private static IChangePasswordError WrongCurrentPassword(SignInFailureCount counted, Instant now)
        => SignInPolicy.Answer<IChangePasswordError>(counted, now, left => new CurrentPasswordWrong(left), cooldown => cooldown);

    public async Task<ServiceResult<AdminCreatedUser, IAdminCreateUserError>> AdminCreateUserAsync(string username, string email, bool isAdmin, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(username);
        ArgumentNullException.ThrowIfNull(email);

        var normalizedUsername = IdentityNormalizer.Normalize(username);
        var normalizedEmail = IdentityNormalizer.Normalize(email);

        var identityError = validator.ValidateIdentity(normalizedUsername, normalizedEmail);
        if (identityError is not null)
            return ServiceResult.Fail<AdminCreatedUser, IAdminCreateUserError>(identityError);

        if (await users.AnyByUsernameAsync(normalizedUsername, ct))
            return new UsernameTaken();

        if (await users.AnyByEmailAsync(normalizedEmail, ct))
            return new EmailTaken();

        var user = new User
        {
            Id = guidFactory.NewGuid(),
            Username = normalizedUsername,
            Email = normalizedEmail,
            IsAdmin = isAdmin,
            SecurityStamp = guidFactory.NewGuid(),
        };
        string temporaryPassword;
        using (var hashing = await passwordHasher.ReserveAsync(ct))
            temporaryPassword = TemporaryPassword.Issue(user, hashing);

        users.Add(user);

        try
        {
            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: "23505" } postgresException)
        {
            return ServiceResult.Fail<AdminCreatedUser, IAdminCreateUserError>(DetectConstraintError(postgresException));
        }

        return new AdminCreatedUser(user.Id, user.Username, user.Email, user.IsAdmin, temporaryPassword);
    }

    private static IIdentityRejection DetectConstraintError(PostgresException postgresException)
        => postgresException.ConstraintName switch
        {
            UserIndexNames.EmailUnique => new EmailTaken(),
            UserIndexNames.UsernameUnique => new UsernameTaken(),
            _ => throw new UnreachableException($"Unexpected unique constraint violation: {postgresException.ConstraintName}"),
        }; // ix_users_username is the only other unique constraint on User
}
