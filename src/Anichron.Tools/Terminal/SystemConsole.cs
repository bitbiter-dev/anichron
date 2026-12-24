namespace Anichron.Tools.Terminal;

internal sealed class SystemConsole : IConsole
{
    public bool IsInputRedirected => Console.IsInputRedirected;

    public TextReader In => Console.In;

    public bool KeyAvailable => Console.KeyAvailable;

    public char ReadKey() => Console.ReadKey(intercept: true).KeyChar;

    public string? ReadLine() => Console.ReadLine();
}
