namespace Anichron.Tools.MarkReady;

/// <summary>The waits of <see cref="ReadyMarker"/>.</summary>
/// <param name="Poll">Between looks.</param>
/// <param name="Timeout">How long both waits may take together.</param>
internal sealed record MarkReadySettings(TimeSpan Poll, TimeSpan Timeout)
{
    public static MarkReadySettings Default => new(TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(10));
}
