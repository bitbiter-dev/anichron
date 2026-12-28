namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>The blocks a GIF is made of after its header.</summary>
internal static class GifBlock
{
    public const byte Extension = 0x21;
    public const byte Picture = 0x2C;
    public const byte Trailer = 0x3B;
    private const byte application = 0xFF;
    private const byte applicationLength = 11;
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
    private static int AfterPicture(ReadOnlySpan<byte> gif, int at)
        => AfterSubBlocks(gif, at + descriptorLength + ColourTableLength(gif, at + descriptorFlags) + 1);

    /// <summary>Where the extensions are, up to the trailer or the file's end.</summary>
    /// <param name="gif">The whole file.</param>
    public static IEnumerable<Range> Extensions(byte[] gif)
    {
        var at = First(gif);
        while (at < gif.Length && gif[at] != Trailer)
        {
            var start = at;
            at = After(gif, at);
            if (gif[start] == Extension)
                yield return start..at;
        }
    }

    /// <summary>What follows a block, or a byte that starts none; the file's end when the block is cut.</summary>
    /// <param name="gif">The whole file.</param>
    /// <param name="at">Where the block starts.</param>
    public static int After(ReadOnlySpan<byte> gif, int at) => gif[at] switch
    {
        Extension => AfterExtension(gif, at),
        Picture => AfterPicture(gif, at),
        _ => at + 1,
    };

    /// <summary>Whether an extension belongs to an application.</summary>
    /// <param name="extension">The whole extension.</param>
    /// <param name="application">The application's identifier and authentication code, 11 bytes.</param>
    public static bool IsOf(ReadOnlySpan<byte> extension, ReadOnlySpan<byte> application)
        => extension is [_, GifBlock.application, applicationLength, ..] && extension[3..].StartsWith(application);

    private static int ColourTableLength(ReadOnlySpan<byte> gif, int flags)
        => gif.Length > flags && (gif[flags] & 0x80) != 0 ? 3 * (2 << (gif[flags] & 0x07)) : 0;

    private static int AfterSubBlocks(ReadOnlySpan<byte> gif, int at)
    {
        while (at < gif.Length && gif[at] != 0)
            at += gif[at] + 1;
        return Math.Min(at + 1, gif.Length);
    }
}
