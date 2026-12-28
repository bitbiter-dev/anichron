using Anichron.Worker.Ingestion.Proxy;
using Anichron.Worker.Settings;
using Microsoft.Extensions.Options;

namespace Anichron.Worker.Tests.Unit.TestDoubles;

internal static class PictureMemories
{
    /// <summary>A memory whose allowance is <paramref name="bytes"/>.</summary>
    /// <param name="bytes">The allowance; the half byte on top keeps the division from losing one.</param>
    public static PictureMemory Of(long bytes)
        => new(Options.Create(new WorkerSettings { PictureMemoryGigabytes = (bytes + 0.5) / 1e9 }));

    /// <summary>A decoder at the default settings.</summary>
    public static MagickImageDecoder Decoder() => new(new PictureMemory(Options.Create(new WorkerSettings())));

    /// <summary>Whether exactly <paramref name="bytes"/> are free, while nobody waits.</summary>
    /// <param name="memory">The memory.</param>
    /// <param name="bytes">The bytes.</param>
    public static async Task ShouldHaveFreeAsync(this PictureMemory memory, long bytes)
    {
        var all = memory.ReserveAsync(bytes, CancellationToken.None);
        all.IsCompletedSuccessfully.Should().BeTrue("{0} bytes are free", bytes);
        using var taken = await all;

        using var giveUp = new CancellationTokenSource();
        memory.ReserveAsync(1, giveUp.Token).IsCompleted.Should().BeFalse("only {0} bytes are free", bytes);
        await giveUp.CancelAsync();
    }
}
