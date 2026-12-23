namespace Anichron.Worker.Files;

public sealed class RefusedOriginalException : Exception
{
    public RefusedOriginalException() { }

    public RefusedOriginalException(string relativePath)
        : base($"{relativePath} is not the file at its path under the storage root.") { }

    public RefusedOriginalException(string message, Exception innerException) : base(message, innerException) { }
}
