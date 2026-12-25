namespace Anichron.Tools.Terminal;

/// <summary>The maintainer quit the wizard.</summary>
public sealed class QuitException : Exception
{
    public QuitException()
    {
    }

    public QuitException(string message)
        : base(message)
    {
    }

    public QuitException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
