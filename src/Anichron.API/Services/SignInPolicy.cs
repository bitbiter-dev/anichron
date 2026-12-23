using Anichron.Core.Data.Repository;

namespace Anichron.API.Services;

/// <summary>Turns a name's sign-in tries into the answer to a try that is not let through.</summary>
internal static class SignInPolicy
{
    /// <summary>Whether a try counted this far has its passphrase checked.</summary>
    /// <param name="count">The name's count after this try.</param>
    /// <returns>False once the try is past the allowed tries.</returns>
    internal static bool Checks(SignInFailureCount count) => count.Failures <= SignInTries.Allowed;

    /// <summary>The answer to a wrong try, or to one not checked: the tries left once few are, or the cooldown.</summary>
    /// <typeparam name="TError">The route's error.</typeparam>
    /// <param name="count">The name's count after this try.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="wrong">The route's wrong-passphrase error, given the tries left once few are left.</param>
    /// <param name="cooldown">The route's error for the cooldown.</param>
    /// <returns>The route's error.</returns>
    internal static TError Answer<TError>(SignInFailureCount count, Instant now, Func<int?, TError> wrong, Func<SignInCooldown, TError> cooldown)
        => (SignInTries.Allowed - count.Failures) switch
        {
            <= 0 => cooldown(Cooldown(count.ExpiresAt - now)),
            <= SignInTries.Warned and var left => wrong(left),
            _ => wrong(null),
        };

    private static SignInCooldown Cooldown(Duration left) => new((int)Math.Ceiling(left.TotalSeconds));
}
