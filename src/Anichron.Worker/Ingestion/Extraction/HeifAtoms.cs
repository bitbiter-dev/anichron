using MetadataExtractor.Formats.QuickTime;
using MetadataExtractor.IO;

namespace Anichron.Worker.Ingestion.Extraction;

/// <summary>The boxes that describe a HEIF's items.</summary>
internal static class HeifAtoms
{
    private const int versionAndFlags = 4;

    /// <summary>Goes through the boxes in the file's <c>meta</c> box.</summary>
    /// <param name="stream">The file, positioned at its start.</param>
    /// <param name="handler">Gets each box.</param>
    public static void ProcessMeta(Stream stream, Action<AtomCallbackArgs> handler)
        => QuickTimeReader.ProcessAtoms(stream, top =>
        {
            if (top.TypeString != "meta")
                return;
            top.Reader.Skip(versionAndFlags);
            QuickTimeReader.ProcessAtoms(stream, handler, top.BytesLeft);
        });

    /// <summary>Takes the version and flags a full box starts with.</summary>
    /// <param name="reader">The box's content.</param>
    public static (int Version, int Flags) FullBoxHeader(SequentialReader reader)
    {
        var version = reader.GetByte();
        reader.Skip(2);
        return (version, reader.GetByte());
    }
}
