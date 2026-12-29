namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>An item a HEIF lists.</summary>
/// <param name="Id">The item's id.</param>
/// <param name="Type">The four characters of its type.</param>
/// <param name="TypeAt">Where the type is in the <c>meta</c> box, after the box's version.</param>
internal sealed record HeifItem(uint Id, string Type, int TypeAt);
