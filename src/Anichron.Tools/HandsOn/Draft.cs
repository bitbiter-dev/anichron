using Anichron.Tools.Terminal;

namespace Anichron.Tools.HandsOn;

/// <summary>What was typed for a check and is not recorded, each a line to edit.</summary>
internal sealed class Draft
{
    /// <summary>What an issue saw, or a note.</summary>
    public string Seen { get; set; } = "";

    public string Expected { get; set; } = "";

    public string Reason { get; set; } = "";

    public string Images { get; set; } = "";

    /// <summary>The draft of an answer taken back.</summary>
    /// <param name="result">The answer.</param>
    /// <param name="images">Its images that went back where they came from.</param>
    public static Draft Of(Result result, IEnumerable<string> images) => new()
    {
        Seen = result.Seen ?? result.Note ?? "",
        Expected = result.Expected ?? "",
        Reason = result.Reason ?? "",
        Images = DraggedPaths.Join(images),
    };
}
