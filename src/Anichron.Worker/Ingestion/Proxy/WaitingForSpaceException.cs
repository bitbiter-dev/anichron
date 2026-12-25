namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>A file's proxies do not fit on the proxy disk now: the file waits for space.</summary>
public sealed class WaitingForSpaceException : Exception
{
    public WaitingForSpaceException()
        : base("The proxies don't fit on the proxy disk above the reserve.")
    {
    }

    public WaitingForSpaceException(string message)
        : base(message)
    {
    }

    public WaitingForSpaceException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
