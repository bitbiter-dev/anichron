using System.Text.Json;

namespace Anichron.Worker.Ingestion.Proxy;

internal sealed record VideoColour(string? Transfer, string? Primaries, string? Matrix)
{
    internal static VideoColour Bt709 => new("bt709", "bt709", "bt709");

    internal IReadOnlyList<string> TagArguments()
        => ["-color_primaries", Primaries!, "-color_trc", Transfer!, "-colorspace", Matrix!];

    /// <summary>The filters that turn a frame of this colour into BT.709, or null when it already is.</summary>
    /// <param name="output">The filters that leave linear BT.709 light, in the target's pixel format.</param>
    internal string? Bt709Filter(string output)
    {
        var hdr = Transfer is "arib-std-b67" or "smpte2084";
        var transfer = Known(Transfer, ["arib-std-b67", "smpte2084", "smpte170m", "smpte240m", "linear", "iec61966-2-1", "bt2020-10", "bt2020-12"], "bt709");
        var primaries = Known(Primaries, ["bt470m", "bt470bg", "smpte170m", "smpte240m", "film", "bt2020", "smpte431", "smpte432"], hdr ? "bt2020" : "bt709");
        var matrix = Known(Matrix, ["fcc", "bt470bg", "smpte170m", "smpte240m", "bt2020nc"], hdr ? "bt2020nc" : "bt709");
        if (this with { Transfer = transfer, Primaries = primaries, Matrix = matrix } == Bt709)
            return null;

        var toneMap = hdr ? ",tonemap=tonemap=mobius" : string.Empty;
        return $"zscale=tin={transfer}:pin={primaries}:min={matrix}:t=linear:npl=100,format=gbrpf32le,zscale=p=bt709{toneMap},{output}";
    }

    private static string Known(string? value, string[] known, string fallback)
        => known.Contains(value) ? value! : fallback;
}

internal static class VideoColourProbe
{
    public static async Task<VideoColour> ProbeColourAsync(
        this IProcessLauncher processLauncher, string ffprobePath, string sourcePath, CancellationToken ct)
    {
        var output = await processLauncher.RunFfmpegQuietlyAsync(
            ffprobePath,
            ["-select_streams", "v:0", "-show_entries", "stream=color_transfer,color_primaries,color_space", "-of", "json", sourcePath],
            ct);
        using var json = JsonDocument.Parse(output);
        var stream = json.RootElement.GetProperty("streams").EnumerateArray().FirstOrDefault();
        return new VideoColour(Read(stream, "color_transfer"), Read(stream, "color_primaries"), Read(stream, "color_space"));
    }

    private static string? Read(JsonElement stream, string name)
        => stream.ValueKind == JsonValueKind.Object && stream.TryGetProperty(name, out var value) ? value.GetString() : null;
}
