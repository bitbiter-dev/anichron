using Anichron.Core.Data.Repository;

namespace Anichron.API.Tests.Unit.Services;

/// <summary>Counts per name exactly as given, so a caller that does not normalise counts two spellings apart.</summary>
internal sealed class FakeSignInFailures : ISignInFailures
{
    private readonly Dictionary<string, SignInFailureCount> counts = [with(StringComparer.Ordinal)];

    public Task<Duration?> FindCooldownAsync(string name, Instant now, CancellationToken ct)
        => Task.FromResult(
            counts.TryGetValue(name, out var count) && count.Failures >= SignInTries.Allowed && count.ExpiresAt > now
                ? count.ExpiresAt - now
                : (Duration?)null);

    public Task<SignInFailureCount> RecordAsync(string name, Instant now, CancellationToken ct)
    {
        var next = counts.TryGetValue(name, out var count) && count.ExpiresAt > now
            ? Next(count, now)
            : new SignInFailureCount(1, now + SignInTries.IdleWindow);
        counts[name] = next;
        return Task.FromResult(next);
    }

    public Task ClearAsync(IReadOnlyCollection<string> names, CancellationToken ct)
    {
        foreach (var name in names)
            counts.Remove(name);
        return Task.CompletedTask;
    }

    private static SignInFailureCount Next(SignInFailureCount count, Instant now)
    {
        if (count.Failures >= SignInTries.Allowed)
            return count;
        var failures = count.Failures + 1;
        return new(failures, now + (failures >= SignInTries.Allowed ? SignInTries.Cooldown : SignInTries.IdleWindow));
    }
}
