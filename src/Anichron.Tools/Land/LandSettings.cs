using System.Globalization;

namespace Anichron.Tools.Land;

/// <summary>The waits <c>scripts/land.sh</c>'s header names, in seconds.</summary>
/// <param name="Poll">Between checks.</param>
/// <param name="Timeout">The longest wait for one round of CI and the required checks.</param>
/// <param name="MergeWindow">How long a merge that cannot reach GitHub, or a refused merge of a BLOCKED or UNKNOWN PR, is tried again.</param>
/// <param name="MergeCall">How long one merge call may take.</param>
internal sealed record LandSettings(int Poll, int Timeout, int MergeWindow, int MergeCall)
{
    public static LandSettings From(Func<string, string?> environment)
        => new(
            Whole(environment, "LAND_POLL_SECONDS", 30),
            Whole(environment, "LAND_TIMEOUT_MINUTES", 120) * 60,
            Whole(environment, "LAND_MERGE_SECONDS", 300),
            Whole(environment, "LAND_MERGE_CALL_SECONDS", 120));

    private static int Whole(Func<string, string?> environment, string name, int fallback)
    {
        var value = environment(name);
        if (string.IsNullOrEmpty(value))
            return fallback;
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var whole)
            ? whole
            : throw new LandStopException($"{name} must be a whole number, not '{value}'", 2);
    }
}
