namespace Anichron.Tools.Tests.Unit.HandsOn;

/// <summary>The keys that start a run, up to its first area.</summary>
internal static class StartKeys
{
    public const string Phone = "1";
    public const string Laptop = "2";

    public const string Blocking = "1";
    public const string All = "2";
    public const string SinceLast = "3";

    /// <summary>Skips the baseline, the one thing a testbed with the latest build and no knobs offers.</summary>
    public const string NoBaseline = "s";

    /// <summary>Leaves what a resume's preflight printed, once it was read.</summary>
    public const string GoOn = "\n";

    /// <summary>A new run's keys: over all checks in every area on the phone, unless said otherwise.</summary>
    /// <param name="device">The device's number.</param>
    /// <param name="scope">The scope's number.</param>
    /// <param name="areas">The areas' numbers; empty for all, <c>null</c> when nothing is left to ask.</param>
    /// <param name="os">The OS and version.</param>
    /// <param name="browser">The browser and version.</param>
    /// <param name="menu">The keys at the menu of unfinished runs, when it is shown.</param>
    /// <param name="preflight">The keys the preflight takes.</param>
    public static string NewRun(
        string device = Phone,
        string scope = All,
        string? areas = "",
        string os = "iOS",
        string browser = "Safari",
        string menu = "",
        string preflight = NoBaseline)
        => $"{device}\n{menu}{preflight}{scope}\n{(areas is null ? "" : $"{areas}\n")}{os}\n{browser}\n";

    /// <summary>The keys that resume one of the phone's unfinished runs.</summary>
    /// <param name="run">Its number in the menu, the newest first.</param>
    /// <param name="preflight">The keys the preflight takes.</param>
    public static string Resume(int run = 1, string preflight = "") => $"{Phone}\n{run}\n\n{preflight}{GoOn}";
}
