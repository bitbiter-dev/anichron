namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>The codec of a HEIF's pictures, which its items name and its brand does not.</summary>
internal static class HeifCodec
{
    private static string[] NotCoded => ["grid", "iovl", "iden", "tmap", "Exif", "mime"];

    /// <summary>
    /// Whether every coded picture in the file is HEVC, its tiles and alpha included; false when there is none, when any item is
    /// of a type not known here, and when the file has a <c>mini</c> box, which the decoder reads instead of the items.
    /// </summary>
    /// <param name="file">The whole file, which <see cref="HeifCanvasSize"/> could read.</param>
    public static bool IsHevcAlone(ReadOnlySpan<byte> file)
    {
        if (IsoBox.ContentsOf(file, "mini"u8).Count > 0)
            return false;

        var types = new HashSet<string?>();
        foreach (var meta in IsoBox.ContentsOf(file, "meta"u8))
            types.UnionWith(HeifItemList.Read(IsoBox.AfterVersion(meta)).Select(item => item?.Type));
        types.ExceptWith(NotCoded);
        return types.SetEquals(["hvc1"]);
    }
}
