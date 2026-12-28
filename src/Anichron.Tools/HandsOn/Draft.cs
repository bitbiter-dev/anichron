using Anichron.Tools.Terminal;

namespace Anichron.Tools.HandsOn;

/// <summary>What was typed for a check and is not recorded, each a line to edit.</summary>
internal sealed class Draft
{
    public string Finding { get; set; } = "";

    public string Reason { get; set; } = "";

    public string Images { get; set; } = "";

    /// <summary>The draft that changes an answer.</summary>
    /// <param name="result">The answer.</param>
    /// <param name="folder">The folder its images are relative to.</param>
    public static Draft Of(Result result, string folder) => new()
    {
        Finding = result.Finding ?? "",
        Reason = result.Reason ?? "",
        Images = DraggedPaths.Join(result.Images.Select(image => Path.Combine(folder, image))),
    };
}
