namespace Anichron.Worker.Ingestion.Proxy;

internal sealed record VideoCodec(
    string Name,
    IReadOnlyList<string> Encoders,
    string PixelFormat,
    string Profile,
    string Level,
    IReadOnlyList<string> ColourTags)
{
    internal static VideoCodec H264 => new(
        "H.264",
        [H264Encoder.QuickSync, H264Encoder.Nvenc, H264Encoder.Software],
        "yuv420p",
        "high",
        "4.0",
        ["-color_primaries", "bt709", "-color_trc", "bt709", "-colorspace", "bt709"]);

    internal string SoftwareEncoder => Encoders[^1];

    internal string Bt709Output => $"zscale=t=bt709:m=bt709:r=tv,format={PixelFormat}";

    internal IReadOnlyList<string> EncodeArguments(string encoder)
        => ["-c:v", encoder, "-pix_fmt", PixelFormat, "-profile:v", Profile, "-level:v", Level, .. ColourTags, "-a53cc", "0"];
}

internal static class H264Encoder
{
    internal const string QuickSync = "h264_qsv";
    internal const string Nvenc = "h264_nvenc";
    internal const string Software = "libx264";
}
