using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace Anichron.Core.Data.Repository;

/// <summary>How many wrong sign-in tries a name gets, and how long its count and cooldown last.</summary>
public static class SignInTries
{
    public const int Allowed = 10;

    /// <summary>The tries left from which a wrong try says how many are left.</summary>
    public const int Warned = 2;

    /// <summary>Gets how long a count lasts after a wrong try that does not start a cooldown.</summary>
    public static Duration IdleWindow => Duration.FromMinutes(5);

    /// <summary>Gets how long a name waits after its last allowed wrong try.</summary>
    public static Duration Cooldown => Duration.FromMinutes(5);
}

/// <summary>A name's wrong tries after one more, and when that count starts again.</summary>
/// <param name="Failures">The wrong tries, this one included.</param>
/// <param name="ExpiresAt">When the count, or its cooldown, ends.</param>
public sealed record SignInFailureCount(int Failures, Instant ExpiresAt);

/// <summary>Wrong sign-in tries counted per typed name, normalised as sign-in matches it.</summary>
public interface ISignInFailures
{
    /// <summary>The time left in the name's cooldown.</summary>
    /// <param name="name">The typed name.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The time left, or null when the name is not in a cooldown.</returns>
    Task<Duration?> FindCooldownAsync(string name, Instant now, CancellationToken ct);

    /// <summary>Counts one more wrong try, starting again after an expired count, and forgets every expired count.</summary>
    /// <param name="name">The typed name.</param>
    /// <param name="now">The current instant.</param>
    /// <param name="ct">Cancels the write.</param>
    /// <returns>The name's count after this try.</returns>
    Task<SignInFailureCount> RecordAsync(string name, Instant now, CancellationToken ct);

    /// <summary>Forgets the names' counts and cooldowns.</summary>
    /// <param name="names">The names.</param>
    /// <param name="ct">Cancels the delete.</param>
    Task ClearAsync(IReadOnlyCollection<string> names, CancellationToken ct);
}

public sealed class EfSignInFailures(AnichronDbContext db) : ISignInFailures
{
    public async Task<Duration?> FindCooldownAsync(string name, Instant now, CancellationToken ct)
    {
        var key = KeyOf(name);
        var endsAt = await db.SignInFailures
            .Where(f => f.NameHash == key && f.Failures >= SignInTries.Allowed && f.ExpiresAt > now)
            .Select(f => (Instant?)f.ExpiresAt)
            .FirstOrDefaultAsync(ct);
        return endsAt - now;
    }

    // Stryker disable all
    public async Task<SignInFailureCount> RecordAsync(string name, Instant now, CancellationToken ct)
    {
        var key = KeyOf(name);
        var idleEnd = now + SignInTries.IdleWindow;
        var cooldownEnd = now + SignInTries.Cooldown;
        var counted = await db.Database.SqlQuery<SignInFailureCount>(
            $"""
            INSERT INTO "SignInFailures" AS f ("NameHash", "Failures", "ExpiresAt")
            VALUES ({key}, 1, {idleEnd})
            ON CONFLICT ("NameHash") DO UPDATE SET
                "Failures" = CASE
                    WHEN f."ExpiresAt" <= {now} THEN 1
                    WHEN f."Failures" >= {SignInTries.Allowed} THEN f."Failures"
                    ELSE f."Failures" + 1 END,
                "ExpiresAt" = CASE
                    WHEN f."ExpiresAt" <= {now} THEN {idleEnd}
                    WHEN f."Failures" >= {SignInTries.Allowed} THEN f."ExpiresAt"
                    WHEN f."Failures" + 1 >= {SignInTries.Allowed} THEN {cooldownEnd}
                    ELSE {idleEnd} END
            RETURNING "Failures", "ExpiresAt"
            """).ToListAsync(ct);
        await db.SignInFailures.Where(f => f.ExpiresAt <= now).ExecuteDeleteAsync(ct);
        return counted.Single();
    }

    // Stryker disable all
    public async Task ClearAsync(IReadOnlyCollection<string> names, CancellationToken ct)
    {
        var keys = names.Select(KeyOf).ToList();
        await db.SignInFailures.Where(f => keys.Contains(f.NameHash)).ExecuteDeleteAsync(ct);
    }

    private static byte[] KeyOf(string name) => SHA256.HashData(Encoding.UTF8.GetBytes(IdentityNormalizer.Normalize(name)));
}
