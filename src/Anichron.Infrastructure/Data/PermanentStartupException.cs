namespace Anichron.Infrastructure.Data;

/// <summary>A start-up failure that another attempt cannot fix, so <see cref="DatabaseStartupRetry"/>
/// rethrows it at once.</summary>
/// <param name="message">What the operator reads.</param>
public abstract class PermanentStartupException(string message) : Exception(message);
