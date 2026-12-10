using Anichron.Core.Data.Repository;

namespace Anichron.API.Services;

/// <summary>Turns a name's wrong sign-in tries into the sign-in's answer.</summary>
internal static class SignInPolicy
{
    private const int warnedTries = 2;

    internal static ILoginError Answer(SignInFailureCount count, Instant now)
        => (SignInTries.Allowed - count.Failures) switch
        {
            <= 0 => Cooldown(count.ExpiresAt - now),
            <= warnedTries and var left => new InvalidCredentials(left),
            _ => new InvalidCredentials(),
        };

    internal static SignInCooldown Cooldown(Duration left) => new((int)Math.Ceiling(left.TotalSeconds));
}
