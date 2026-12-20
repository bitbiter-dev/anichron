using Anichron.Tools.Mutation;

namespace Anichron.Tools.Tests.Unit.Mutation;

/// <summary>
/// A repository at <paramref name="root"/> whose merge-base with <c>base</c> is <see cref="MergeBase"/>. Its changes
/// are set by hand; of the pathspecs it reads only the first, <c>src</c> or <c>src/*.cs</c>, and records them all.
/// </summary>
/// <param name="root">Its top level.</param>
internal sealed class FakeMutationGit(string root) : IMutationGit
{
    public const string MergeBase = "0123456789abcdef0123456789abcdef01234567";

    /// <summary>Each changed path, and whether it was deleted.</summary>
    public Dictionary<string, bool> Changes { get; } = [];

    /// <summary>The files at the merge-base that <see cref="ShowAsync"/> reads.</summary>
    public Dictionary<string, string> AtBase { get; } = [];

    public List<IReadOnlyList<string>> Pathspecs { get; } = [];

    public Task<string> TopLevelAsync(CancellationToken ct) => Task.FromResult(root);

    public Task<string?> MergeBaseAsync(string reference, CancellationToken ct)
        => Task.FromResult(reference == "base" ? MergeBase : null);

    public Task<IReadOnlyList<string>> ChangedAsync(
        string mergeBase, IReadOnlyList<string> pathspecs, bool deleted, CancellationToken ct)
    {
        mergeBase.Should().Be(MergeBase);
        Pathspecs.Add(pathspecs);
        Func<string, bool> matches = pathspecs[0] switch
        {
            "src" => path => path.StartsWith("src/", StringComparison.Ordinal),
            "src/*.cs" => path => path.StartsWith("src/", StringComparison.Ordinal) && path.EndsWith(".cs", StringComparison.Ordinal),
            var other => throw new InvalidOperationException($"unexpected pathspec {other}"),
        };
        IReadOnlyList<string> changed = [.. Changes
            .Where(change => matches(change.Key) && (deleted || !change.Value))
            .Select(change => change.Key)
            .Order(StringComparer.Ordinal)];
        return Task.FromResult(changed);
    }

    public Task<string?> ShowAsync(string commit, string path, CancellationToken ct)
    {
        commit.Should().Be(MergeBase);
        return Task.FromResult(AtBase.GetValueOrDefault(path));
    }
}
