using Anichron.Worker.Files;

namespace Anichron.Worker.Ingestion.Pipeline;

/// <summary>The item's second file, held for the whole item.</summary>
/// <param name="File">The file's paths.</param>
/// <param name="Original">The held file.</param>
internal sealed record HeldSecondaryFile(SecondaryFileDescriptor File, OriginalFile Original) : IDisposable
{
    public void Dispose() => Original.Dispose();
}
