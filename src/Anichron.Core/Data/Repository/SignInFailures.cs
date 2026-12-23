using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using System.Text;

namespace Anichron.Core.Data.Repository;

/// <summary>How many sign-in tries a name gets checked, and how long its count and cooldown last.</summary>
public static class SignInTries
{
    public const int Allowed = 10;

    /// <summary>The tries left from which a wrong try says how many are left.</summary>
    public const int Warned = 2;

    /// <summary>Gets how long a count lasts after a try that does not start a cooldown.</summary>
    public static Duration IdleWindow => Duration.FromMinutes(5);

    /// <summary>Gets how long a name waits after its last allowed try.</summary>
    public static Duration Cooldown => Duration.FromMinutes(5);
}

/// <summary>A name's tries after one more, and when that count starts again.</summary>
/// <param name="Failures">The tries counted, this one included; past <see cref="SignInTries.Allowed"/> the try is not checked.</param>
/// <param name="ExpiresAt">When the count, or its cooldown, ends.</param>
public sealed record SignInFailureCount(int Failures, Instant ExpiresAt);

/// <summary>Sign-in tries counted per typed name, normalised as sign-in matches it, each before its check.</summary>
public interface ISignInFailures
{
    /// <summary>Counts one more try, starting again after an expired count, and forgets every expired count.</summary>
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
