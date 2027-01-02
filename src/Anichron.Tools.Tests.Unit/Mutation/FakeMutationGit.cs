using Anichron.Tools.Mutation;
using System.Text.RegularExpressions;

namespace Anichron.Tools.Tests.Unit.Mutation;

/// <summary>
/// A repository at <paramref name="root"/> whose merge-base with <c>base</c> is <see cref="MergeBase"/>. Its changes
/// are set by hand. It reads the first pathspec, <c>src</c> or <c>src/*.cs</c>, else only <c>:(literal)</c> and <c>:(glob)</c> ones
/// (plain paths too in <see cref="MutationSetup.InputsOf(string, IEnumerable{string})"/>'s), and the <c>:(exclude,glob)</c> ones, and records them all. Every file on disk outside <c>bin</c> and <c>obj</c> is tracked.
/// </summary>
/// <param name="root">Its top level.</param>
internal sealed class FakeMutationGit(string root) : IMutationGit
{
    public const string MergeBase = "0123456789abcdef0123456789abcdef01234567";

    private const string excludeGlob = ":(exclude,glob)";
    private const string literal = ":(literal)";
    private const string glob = ":(glob)";

    /// <summary>Each changed path, and whether it was deleted.</summary>
    public Dictionary<string, bool> Changes { get; } = [];

    /// <summary>The files at the merge-base that <see cref="ShowAsync"/> reads.</summary>
    public Dictionary<string, string> AtBase { get; } = [];

    /// <summary>What changed since each earlier commit that still exists, a retest's pathspecs not read.</summary>
    public Dictionary<string, IReadOnlyList<string>> Since { get; } = [];

    /// <summary>The pathspecs of the last read of <see cref="Since"/>.</summary>
    public IReadOnlyList<string> SincePathspecs { get; private set; } = [];

    public List<IReadOnlyList<string>> Pathspecs { get; } = [];

    /// <summary>The files on disk that git does not track.</summary>
    public HashSet<string> Untracked { get; } = [];

    public Task<string> TopLevelAsync(CancellationToken ct) => Task.FromResult(root);

    public Task<string?> MergeBaseAsync(string reference, CancellationToken ct)
        => Task.FromResult(reference == "base" ? MergeBase : null);

    public Task<IReadOnlyList<string>> ChangedAsync(
        string commit, IReadOnlyList<string> pathspecs, bool deleted, CancellationToken ct)
    {
        if (Since.TryGetValue(commit, out var since))
        {
            deleted.Should().BeTrue("a deleted file is a change too");
            SincePathspecs = pathspecs;
            return Task.FromResult(since);
        }

        commit.Should().Be(MergeBase);
        Pathspecs.Add(pathspecs);
        Func<string, bool> matches = pathspecs[0] switch
        {
            "src" => path => path.StartsWith("src/", StringComparison.Ordinal),
            "src/*.cs" => path => path.StartsWith("src/", StringComparison.Ordinal) && path.EndsWith(".cs", StringComparison.Ordinal),
            ".config/dotnet-tools.json" => path => pathspecs.Any(pathspec => Names(pathspec, path)),
            [':', '(', 'l', ..] => path => pathspecs.Contains(literal + path),
            [':', '(', 'g', ..] => path => pathspecs.Any(pathspec => Glob(pathspec[glob.Length..]).IsMatch(path)),
            var other => throw new InvalidOperationException($"unexpected pathspec {other}"),
        };
        if (pathspecs[0] is not ("src" or "src/*.cs" or ".config/dotnet-tools.json")
            && !pathspecs.All(pathspec => pathspec.StartsWith(literal, StringComparison.Ordinal) || pathspec.StartsWith(glob, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException($"unexpected pathspecs {string.Join(' ', pathspecs)}");
        }

        var excluded = Excluded(pathspecs);
        IReadOnlyList<string> changed = [.. Changes
            .Where(change => matches(change.Key) && !excluded(change.Key) && (deleted || !change.Value))
            .Select(change => change.Key)
            .Order(StringComparer.Ordinal)];
        return Task.FromResult(changed);
    }

    public Task<IReadOnlyList<string>> TrackedAsync(IReadOnlyList<string> pathspecs, CancellationToken ct)
    {
        var folder = pathspecs[0];
        folder.Should().NotContainAny(":", "*").And.NotEndWith("/");
        pathspecs.Skip(1).Should().AllSatisfy(pathspec => pathspec.Should().StartWith(excludeGlob));
        var excluded = Excluded(pathspecs);
        IReadOnlyList<string> tracked = [.. Directory.EnumerateFiles(Path.Combine(root, folder), "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(root, file))
            .Where(file => !file.Split('/').Intersect(["bin", "obj"]).Any())
            .Union(Changes.Where(change => change.Value && change.Key.StartsWith($"{folder}/", StringComparison.Ordinal)).Select(change => change.Key))
            .Where(file => !Untracked.Contains(file) && !excluded(file))
            .Order(StringComparer.Ordinal)];
        return Task.FromResult(tracked);
    }

    private static Func<string, bool> Excluded(IReadOnlyList<string> pathspecs)
    {
        var globs = pathspecs
            .Where(pathspec => pathspec.StartsWith(excludeGlob, StringComparison.Ordinal))
            .Select(pathspec => Glob(pathspec[excludeGlob.Length..]))
            .ToList();
        return path => globs.Exists(glob => glob.IsMatch(path));
    }

    public Task<bool> HasCommitAsync(string sha, CancellationToken ct) => Task.FromResult(Since.ContainsKey(sha));

    private static Regex Glob(string pattern)
        => new("^" + Regex.Escape(pattern).Replace(@"\*\*/", "(.*/)?", StringComparison.Ordinal)
            .Replace(@"\*\*", ".*", StringComparison.Ordinal).Replace(@"\*", "[^/]*", StringComparison.Ordinal) + "$");

    public Task<string?> ShowAsync(string commit, string path, CancellationToken ct)
    {
        commit.Should().Be(MergeBase);
        return Task.FromResult(AtBase.GetValueOrDefault(path));
    }

    private static bool Names(string pathspec, string path)
        => pathspec == path
            || pathspec == literal + path
            || path.StartsWith(pathspec + "/", StringComparison.Ordinal)
            || (pathspec.StartsWith(glob, StringComparison.Ordinal) && Glob(pathspec[glob.Length..]).IsMatch(path));
}
