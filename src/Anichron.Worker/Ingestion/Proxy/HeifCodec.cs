namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>The codec of a HEIF's pictures, which its items name and its brand does not.</summary>
internal static class HeifCodec
{
    private static string[] NotCoded => ["grid", "iovl", "iden", "tmap", "Exif", "mime"];

    /// <summary>
    /// Whether every coded picture in the file is HEVC, its tiles and alpha included; false when there is none and when any item is
    /// of a type not known here.
    /// </summary>
    /// <param name="file">The whole file, which <see cref="HeifMetadata"/> and <see cref="HeifCanvasSize"/> could read.</param>
    public static bool IsHevcAlone(ReadOnlySpan<byte> file)
    {
        var types = new HashSet<string?>();
        foreach (var meta in IsoBox.ContentsOf(file, "meta"u8))
            types.UnionWith(HeifItemTable.Read(IsoBox.AfterVersion(meta)).Items.Select(item => item?.Type));
        types.ExceptWith(NotCoded);
        return types.SetEquals(["hvc1"]);
    }
}
