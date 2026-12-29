namespace Anichron.Tools.Land;

/// <summary>How one try ended.</summary>
/// <typeparam name="T">How the retries end.</typeparam>
/// <param name="Ending">How they end when this try is the last.</param>
internal record Retried<T>(T Ending);

/// <summary>A try to be made again.</summary>
/// <typeparam name="T">How the retries end.</typeparam>
/// <param name="Reason">Why it is tried again.</param>
/// <param name="Ending">How they end when there is no time left for another.</param>
internal sealed record Again<T>(string Reason, T Ending) : Retried<T>(Ending);
