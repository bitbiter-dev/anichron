using Anichron.Core.Data.Repository;

namespace Anichron.API.Services;

/// <summary>Turns a name's sign-in tries into the sign-in's answer.</summary>
internal static class SignInPolicy
{
    /// <summary>Whether a try counted this far has its passphrase checked.</summary>
    /// <param name="count">The name's count after this try.</param>
    /// <returns>False once the try is past the allowed tries.</returns>
    internal static bool Checks(SignInFailureCount count) => count.Failures <= SignInTries.Allowed;

    internal static ILoginError Answer(SignInFailureCount count, Instant now)
        => (SignInTries.Allowed - count.Failures) switch
        {
            <= 0 => Cooldown(count.ExpiresAt - now),
            <= SignInTries.Warned and var left => new InvalidCredentials(left),
            _ => new InvalidCredentials(),
        };

    private static SignInCooldown Cooldown(Duration left) => new((int)Math.Ceiling(left.TotalSeconds));
}
