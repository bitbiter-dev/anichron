using Anichron.Worker.Files;
using Anichron.Worker.Ingestion;
using Anichron.Worker.Ingestion.Pipeline;
using System.IO.Abstractions;
using System.IO.Abstractions.TestingHelpers;

namespace Anichron.Worker.Tests.Unit.Files;

/// <summary>Opens originals through a file system; a test refuses a path, or makes it throw, from a given open on.</summary>
/// <param name="fileSystem">The files.</param>
internal sealed class FakeOriginalFiles(IFileSystem fileSystem) : IOriginalFiles
{
    private readonly Dictionary<string, (int FromOpen, Exception? Thrown)> scripted = [with(StringComparer.Ordinal)];
    private readonly Dictionary<string, int> opens = [with(StringComparer.Ordinal)];
    private readonly Lock gate = new();
    private int held;

    /// <summary>The files open now.</summary>
    public int HeldCount
    {
        get
        {
            lock (gate)
                return held;
        }
    }

    /// <summary>Refuses the file from its given open on, the first being 1.</summary>
    /// <param name="absolutePath">The file.</param>
    /// <param name="fromOpen">The first open refused.</param>
    public void Refuse(string absolutePath, int fromOpen = 1) => scripted[absolutePath] = (fromOpen, null);

    /// <summary>Throws on every open of the file.</summary>
    /// <param name="absolutePath">The file.</param>
    /// <param name="thrown">The error.</param>
    public void Throw(string absolutePath, Exception thrown) => scripted[absolutePath] = (1, thrown);

    /// <summary>A file of the file system, held as an original.</summary>
    /// <param name="fileSystem">The files.</param>
    /// <param name="absolutePath">The file.</param>
    public static OriginalFile Held(IFileSystem fileSystem, string absolutePath)
        => new FakeOriginalFiles(fileSystem).Open(
            fileSystem.Path.GetDirectoryName(absolutePath)!, fileSystem.Path.GetFileName(absolutePath))!;

    /// <summary>A path of the file system as an original, read as the file is when a reader asks, missing or not.</summary>
    /// <param name="fileSystem">The files.</param>
    /// <param name="absolutePath">The file.</param>
    public static OriginalFile AsFound(IFileSystem fileSystem, string absolutePath) => new FakeOriginalFile(fileSystem, absolutePath, null);

    /// <summary>The item's primary file as found in the file system.</summary>
    /// <param name="item">The item.</param>
    /// <param name="fileSystem">The files; an empty file system when null.</param>
    public static OriginalFile PrimaryOf(IngestionItem item, IFileSystem? fileSystem = null)
        => AsFound(fileSystem ?? new MockFileSystem(), item.AbsolutePath);

    /// <summary>The item's Live Photo video as found in the file system, or null for a single file.</summary>
    /// <param name="item">The item.</param>
    /// <param name="fileSystem">The files; when null, one holding a one-byte video.</param>
    public static HeldSecondaryFile? SecondaryOf(IngestionItem item, IFileSystem? fileSystem = null)
        => item.SecondaryFile is { } video
            ? new(video, AsFound(fileSystem ?? new MockFileSystem(new Dictionary<string, MockFileData> { [video.AbsolutePath] = new([0x00]) }), video.AbsolutePath))
            : null;

    public int OpensOf(string absolutePath)
    {
        lock (gate)
            return opens.GetValueOrDefault(absolutePath);
    }

    public OriginalFile? Open(string rootPath, string relativePath)
    {
        var path = fileSystem.Path.Combine(rootPath, relativePath);
        int open;
        lock (gate)
            open = opens[path] = opens.GetValueOrDefault(path) + 1;

        if (scripted.TryGetValue(path, out var script) && open >= script.FromOpen)
            return script.Thrown is { } thrown ? throw thrown : null;
        if (!fileSystem.File.Exists(path))
            throw new FileNotFoundException($"Could not find file '{path}'.", path);

        lock (gate)
            held++;
        return new FakeOriginalFile(fileSystem, path, this);
    }

    private void Release()
    {
        lock (gate)
            held--;
    }

    private sealed class FakeOriginalFile(IFileSystem fileSystem, string path, FakeOriginalFiles? owner) : OriginalFile
    {
        private bool disposed;

        public override long Length => fileSystem.FileInfo.New(path).Length;

        public override DateTime LastWriteTimeUtc => fileSystem.FileInfo.New(path).LastWriteTimeUtc;

        public override string ProcessPath => $"/proc/held{path}";

        public override Stream OpenRead()
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            return fileSystem.File.OpenRead(path);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !disposed)
            {
                owner?.Release();
                disposed = true;
            }
        }
    }
}
