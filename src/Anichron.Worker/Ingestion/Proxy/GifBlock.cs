namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>The blocks a GIF is made of after its header.</summary>
internal static class GifBlock
{
    public const byte Extension = 0x21;
    public const byte Picture = 0x2C;
    public const byte Trailer = 0x3B;
    private const int headerLength = 13;
    private const int headerFlags = 10;
    private const int descriptorLength = 10;
    private const int descriptorFlags = 9;

    /// <summary>Where the first block starts, which may be past the end of a cut file.</summary>
    /// <param name="gif">The whole file.</param>
    public static int First(ReadOnlySpan<byte> gif) => headerLength + ColourTableLength(gif, headerFlags);

    /// <summary>What follows an extension; the file's end when it is cut.</summary>
    /// <param name="gif">The whole file.</param>
    /// <param name="at">Where the extension starts.</param>
    public static int AfterExtension(ReadOnlySpan<byte> gif, int at) => AfterSubBlocks(gif, at + 2);

    /// <summary>What follows a picture; the file's end when it is cut.</summary>
    /// <param name="gif">The whole file.</param>
    /// <param name="at">Where its descriptor starts.</param>
    public static int AfterPicture(ReadOnlySpan<byte> gif, int at)
        => AfterSubBlocks(gif, at + descriptorLength + ColourTableLength(gif, at + descriptorFlags) + 1);

    private static int ColourTableLength(ReadOnlySpan<byte> gif, int flags)
        => gif.Length > flags && (gif[flags] & 0x80) != 0 ? 3 * (2 << (gif[flags] & 0x07)) : 0;

    private static int AfterSubBlocks(ReadOnlySpan<byte> gif, int at)
    {
        while (at < gif.Length && gif[at] != 0)
            at += gif[at] + 1;
        return Math.Min(at + 1, gif.Length);
    }
}
