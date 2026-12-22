using Anichron.Worker.Files;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>A video FFmpeg reads, with the demuxer its format names, so its content picks no other input.</summary>
/// <param name="Path">The path FFmpeg opens.</param>
/// <param name="Demuxer">The demuxer FFmpeg reads it with.</param>
internal sealed record VideoInput(string Path, string Demuxer)
{
    public IReadOnlyList<string> Arguments => ["-f", Demuxer, "-protocol_whitelist", "file", "-i", Path];

    /// <summary>The held original, read with the demuxer of the format its name has.</summary>
    /// <param name="original">The held file.</param>
    /// <param name="path">The file's path, whose extension names its format.</param>
    public static VideoInput Of(OriginalFile original, string path)
        => new(original.ProcessPath, MediaFormats.Of(path)!.Demuxer!);
}
