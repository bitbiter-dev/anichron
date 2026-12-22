using Anichron.Worker.Files;

namespace Anichron.Tests.Integration.Originals;

/// <summary>The real originals, with one file swapped for a link just before, or just after, its given open.</summary>
/// <param name="inner">The real originals.</param>
internal sealed class SwappingOriginals(IOriginalFiles inner) : IOriginalFiles
{
    private readonly Dictionary<string, int> opens = [];
    private readonly Lock gate = new();

    public (string Path, int Open, bool AfterIt, string Target)? Swap { get; set; }

    public OriginalFile? Open(string rootPath, string relativePath)
    {
        var path = $"{rootPath}/{relativePath}";
        int open;
        lock (gate)
            open = opens[path] = opens.GetValueOrDefault(path) + 1;

        var swap = Swap is { } due && due.Path == path && due.Open == open ? due : ((string, int, bool AfterIt, string Target)?)null;
        if (swap is { AfterIt: false } before)
            Libraries.SwapForLink(path, before.Target);
        var file = inner.Open(rootPath, relativePath);
        if (swap is { AfterIt: true } after)
            Libraries.SwapForLink(path, after.Target);
        return file;
    }
}
