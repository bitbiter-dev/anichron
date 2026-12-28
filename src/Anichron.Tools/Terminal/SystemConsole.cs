namespace Anichron.Tools.Terminal;

internal sealed class SystemConsole : IConsole
{
    public bool IsInputRedirected => Console.IsInputRedirected;

    public bool IsOutputRedirected => Console.IsOutputRedirected;

    public TextReader In => Console.In;

    public bool KeyAvailable => Console.KeyAvailable;

    public int Width => Console.WindowWidth;

    public ConsoleKeyInfo ReadKey() => Console.ReadKey(intercept: true);
}
