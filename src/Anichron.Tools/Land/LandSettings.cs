using System.Globalization;

namespace Anichron.Tools.Land;

/// <summary>The waits of a land run, in seconds, read from the environment with the defaults in <see cref="From"/>.</summary>
/// <param name="Poll">Between checks: <c>LAND_POLL_SECONDS</c>.</param>
/// <param name="Timeout">The longest wait for one round of CI and the required checks: <c>LAND_TIMEOUT_MINUTES</c>.</param>
/// <param name="MergeWindow">How long a merge that cannot reach GitHub, or a refused merge of a BLOCKED or UNKNOWN PR, is tried again: <c>LAND_MERGE_SECONDS</c>.</param>
/// <param name="Call">How long one <c>gh</c> call may take before it counts as unreachable: <c>LAND_CALL_SECONDS</c>.</param>
/// <param name="Git">How long one git call on origin, a push with its Git LFS files included, may take before it counts as failed: <c>LAND_GIT_SECONDS</c>.</param>
internal sealed record LandSettings(int Poll, int Timeout, int MergeWindow, int Call, int Git)
{
    public static LandSettings From(Func<string, string?> environment)
        => new(
            Whole(environment, "LAND_POLL_SECONDS", 30),
            Whole(environment, "LAND_TIMEOUT_MINUTES", 120) * 60,
            Whole(environment, "LAND_MERGE_SECONDS", 300),
            Whole(environment, "LAND_CALL_SECONDS", 120),
            Whole(environment, "LAND_GIT_SECONDS", 600));

    private static int Whole(Func<string, string?> environment, string name, int fallback)
    {
        var value = environment(name);
        if (string.IsNullOrEmpty(value))
            return fallback;
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var whole)
            ? whole
            : throw new ToolStopException($"{name} must be a whole number, not '{value}'", 2);
    }
}
