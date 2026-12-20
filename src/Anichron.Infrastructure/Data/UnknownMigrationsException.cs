namespace Anichron.Infrastructure.Data;

/// <summary>The database's migration history holds ids this image does not know: a database made before
/// the baseline, or by a newer image.</summary>
/// <param name="unknown">The ids the message names.</param>
public sealed class UnknownMigrationsException(IEnumerable<string> unknown) : PermanentStartupException(
    "The database holds migrations this version of Anichron does not know: "
    + string.Join(", ", unknown) + ". Another version of Anichron made it: "
    + "run that version again, or restore the dump taken before the upgrade "
    + "(docs/self-hosting.md, \"Roll back\").")
{
    /// <summary>Refuses a history that holds an id <paramref name="known"/> lacks.</summary>
    /// <param name="applied">The ids the database's history holds.</param>
    /// <param name="known">The ids this image's migrations carry.</param>
    /// <exception cref="UnknownMigrationsException">An applied id is not known.</exception>
    public static void ThrowIfAny(IEnumerable<string> applied, IEnumerable<string> known)
    {
        var unknown = applied.Except(known).ToList();
        if (unknown.Count > 0)
            throw new UnknownMigrationsException(unknown);
    }
}
