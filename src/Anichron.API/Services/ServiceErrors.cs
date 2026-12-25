namespace Anichron.API.Services;

public interface IServiceError
{
    TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor);
}

public interface IServiceErrorVisitor<out TResult>
{
    TResult Visit(InviteTokenInvalid error);
    TResult Visit(InvalidUsername error);
    TResult Visit(InvalidEmail error);
    TResult Visit(UsernameTaken error);
    TResult Visit(EmailTaken error);
    TResult Visit(PasswordRejected error);
    TResult Visit(PasswordUnchanged error);
    TResult Visit(InvalidCredentials error);
    TResult Visit(CurrentPasswordWrong error);
    TResult Visit(AccountDisabled error);
    TResult Visit(AccessTokenStale error);
    TResult Visit(SignInCooldown error);
    TResult Visit(RefreshTokenInvalid error);
    TResult Visit(CannotModifySelf error);
    TResult Visit(UserNotFound error);
    TResult Visit(UserWorkRunning error);
    TResult Visit(PathInvalid error);
    TResult Visit(PathAlreadyAssigned error);
    TResult Visit(PathOverlaps error);
}

public interface IRegisterError : IServiceError;

public interface ILoginError : IServiceError;

public interface IRefreshError : IServiceError;

public interface IChangePasswordError : IServiceError;

public interface IAdminCreateUserError : IServiceError;

public interface IUpdateUserError : IServiceError;

public interface IDeleteUserError : IServiceError;

public interface IResetPasswordError : IServiceError;

public interface IAddStorageConfigError : IServiceError;

public interface IIdentityRejection : IRegisterError, IAdminCreateUserError;

public sealed record InviteTokenInvalid : IRegisterError
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}

public sealed record InvalidUsername : IIdentityRejection
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}

public sealed record InvalidEmail : IIdentityRejection
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}

public sealed record UsernameTaken : IIdentityRejection
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}

public sealed record EmailTaken : IIdentityRejection
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}

public abstract record PasswordRejected : IRegisterError, IChangePasswordError
{
    private protected PasswordRejected()
    {
    }

    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);

    public abstract TResult Match<TResult>(Func<TResult> tooShort, Func<TResult> tooLong, Func<TResult> pwned);
}

public sealed record PasswordTooShort : PasswordRejected
{
    public override TResult Match<TResult>(Func<TResult> tooShort, Func<TResult> tooLong, Func<TResult> pwned) => tooShort();
}

public sealed record PasswordTooLong : PasswordRejected
{
    public override TResult Match<TResult>(Func<TResult> tooShort, Func<TResult> tooLong, Func<TResult> pwned) => tooLong();
}

public sealed record PasswordPwned : PasswordRejected
{
    public override TResult Match<TResult>(Func<TResult> tooShort, Func<TResult> tooLong, Func<TResult> pwned) => pwned();
}

/// <summary>The new password of a password change is the current one.</summary>
public sealed record PasswordUnchanged : IChangePasswordError
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}

/// <summary>A wrong passphrase or an unknown name.</summary>
/// <param name="TriesLeft">The wrong tries the name has left before a cooldown, once few are left.</param>
public sealed record InvalidCredentials(int? TriesLeft = null) : ILoginError
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}

/// <summary>A wrong current password at a password change.</summary>
/// <param name="TriesLeft">The tries the username has left before a cooldown, once few are left.</param>
public sealed record CurrentPasswordWrong(int? TriesLeft = null) : IChangePasswordError
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}

public sealed record AccountDisabled : ILoginError, IRefreshError, IChangePasswordError
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}

/// <summary>The access token the request carried was refused since, or was renewed while the request ran.</summary>
public sealed record AccessTokenStale : IChangePasswordError
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}

public sealed record SignInCooldown(int RetryAfterSeconds) : ILoginError, IChangePasswordError
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}

public sealed record RefreshTokenInvalid : IRefreshError
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}

public sealed record CannotModifySelf : IUpdateUserError, IDeleteUserError, IResetPasswordError
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}

public sealed record UserNotFound : IUpdateUserError, IDeleteUserError, IResetPasswordError, IAddStorageConfigError
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}

public sealed record UserWorkRunning : IDeleteUserError
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}

public sealed record PathInvalid : IAddStorageConfigError
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}

public sealed record PathAlreadyAssigned : IAddStorageConfigError
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}

public sealed record PathOverlaps : IAddStorageConfigError
{
    public TResult Accept<TResult>(IServiceErrorVisitor<TResult> visitor) => visitor.Visit(this);
}
