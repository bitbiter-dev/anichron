using Anichron.Tools.MarkReady;

namespace Anichron.Tools.Tests.Unit.MarkReady;

/// <summary>
/// An <see cref="IIssues"/> that answers each read from its list in turn, repeating the last, and records each call.
/// </summary>
internal sealed class FakeIssues : IIssues
{
    private readonly Dictionary<string, int> reads = [];

    public List<IssueView> Views { get; } = [];

    public List<IReadOnlyList<DateTimeOffset>> Labelled { get; } = [];

    public List<IReadOnlyList<ReadinessRun>> Runs { get; } = [];

    public List<string> Calls { get; } = [];

    public Task<IssueView> ViewAsync(int number, CancellationToken ct)
    {
        Calls.Add($"view {number}");
        return Task.FromResult(Next(Views, "view"));
    }

    public List<string> RepositoryLabels { get; } = ["alpha"];

    /// <summary>What each edit does after it is recorded: nothing, or a failure.</summary>
    public Queue<Exception?> Edits { get; } = [];

    public List<CancellationToken> EditSignals { get; } = [];

    public Task<bool> LabelExistsAsync(string label, CancellationToken ct)
    {
        Calls.Add($"exists {label}");
        return Task.FromResult(RepositoryLabels.Contains(label));
    }

    public Task EditLabelsAsync(int number, IReadOnlyList<string> add, IReadOnlyList<string> remove, CancellationToken ct)
    {
        EditSignals.Add(ct);
        Calls.Add($"edit {number}{string.Concat(add.Select(label => $" +{label}"))}{string.Concat(remove.Select(label => $" -{label}"))}");
        return Edits.TryDequeue(out var failure) && failure is not null ? Task.FromException(failure) : Task.CompletedTask;
    }

    public Task<IReadOnlyList<DateTimeOffset>> LabelledAsync(int number, string label, CancellationToken ct)
    {
        Calls.Add($"labelled {number} {label}");
        return Task.FromResult(Next(Labelled, "labelled"));
    }

    public Task<IReadOnlyList<ReadinessRun>> ReadinessRunsAsync(DateTimeOffset since, CancellationToken ct)
    {
        Calls.Add($"runs since {since:O}");
        return Task.FromResult(Next(Runs, "runs"));
    }

    private T Next<T>(List<T> answers, string read)
    {
        var count = reads.GetValueOrDefault(read);
        reads[read] = count + 1;
        return answers[Math.Min(count, answers.Count - 1)];
    }
}
