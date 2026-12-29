using System.Text.Json.Serialization;

namespace Anichron.Tools.Verification;

/// <summary>One check of a run.</summary>
/// <param name="Name">The check, with its test project where it has one.</param>
/// <param name="Slot">What it waited for.</param>
/// <param name="Asked">When it asked for that.</param>
/// <param name="Waited">How long it waited, in seconds.</param>
/// <param name="Seconds">How long it ran after that.</param>
/// <param name="ExitCode">Its command's exit code, or <c>null</c> when a signal ended it.</param>
internal sealed record CheckRun(string Name, Slot Slot, DateTimeOffset Asked, double Waited, double Seconds, int? ExitCode)
{
    [JsonIgnore]
    public bool Passed => ExitCode == 0;
}

/// <summary>A run of <c>scripts/verify.sh</c>, as it is recorded.</summary>
/// <param name="Started">When it started.</param>
/// <param name="Branch">The branch, or <c>null</c> on none.</param>
/// <param name="Commit">The commit.</param>
/// <param name="Uncommitted">Whether files were not committed.</param>
/// <param name="Whole">Whether it was the whole run and not a named check.</param>
/// <param name="Checks">The checks that began to wait or run, in the order they ended.</param>
/// <param name="Skipped">The checks left out because the one they follow did not pass.</param>
/// <param name="Unknown">The changed files that lie in no area.</param>
/// <param name="ExitCode">The run's exit code, or <c>null</c> when a signal ended it.</param>
internal sealed record VerificationRun(
    DateTimeOffset Started, string? Branch, string Commit, bool Uncommitted, bool Whole, IReadOnlyList<CheckRun> Checks,
    IReadOnlyList<string> Skipped, IReadOnlyList<string> Unknown, int? ExitCode);
