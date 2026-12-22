namespace Anichron.Worker.Files;

/// <summary>An original held open after its real path was checked; every read of it goes through the held file.</summary>
internal abstract class OriginalFile : IDisposable
{
    public abstract long Length { get; }

    public abstract DateTime LastWriteTimeUtc { get; }

    /// <summary>A path to the held file that other processes of this container can open.</summary>
    public abstract string ProcessPath { get; }

    /// <summary>A stream of its own over the held file, starting at its beginning.</summary>
    public abstract Stream OpenRead();

    public void Dispose()
    {
        Dispose(disposing: true);
        // Stryker disable once Statement
        GC.SuppressFinalize(this);
    }

    protected abstract void Dispose(bool disposing);
}
