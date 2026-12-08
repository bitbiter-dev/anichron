namespace Anichron.Worker.Ingestion.Proxy;

public sealed class UnreadableImageException : Exception
{
    public UnreadableImageException() { }
    public UnreadableImageException(string message) : base(message) { }
    public UnreadableImageException(string message, Exception innerException) : base(message, innerException) { }
}
