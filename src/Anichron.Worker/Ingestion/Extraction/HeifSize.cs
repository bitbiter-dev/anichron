namespace Anichron.Worker.Ingestion.Extraction;

/// <summary>The size a HEIF declares for an item.</summary>
/// <param name="Width">Its width in pixels.</param>
/// <param name="Height">Its height in pixels.</param>
internal sealed record HeifSize(uint Width, uint Height) : IHeifProperty;
