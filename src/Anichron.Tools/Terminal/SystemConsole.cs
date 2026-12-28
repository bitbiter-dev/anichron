using System.Runtime.InteropServices;

namespace Anichron.Tools.Terminal;

internal sealed class SystemConsole : IConsole
{
    public bool IsInputRedirected => Console.IsInputRedirected;

    public bool IsOutputRedirected => Console.IsOutputRedirected;

    public TextReader In => Console.In;

    public bool KeyAvailable => Console.KeyAvailable;

    public int Width => Console.WindowWidth;

    public int Height => Console.WindowHeight;

    public IDisposable OnResume(Action resumed)
        => OperatingSystem.IsWindows() ? Stream.Null : PosixSignalRegistration.Create(PosixSignal.SIGCONT, _ => resumed());

    public ConsoleKeyInfo ReadKey() => Console.ReadKey(intercept: true);
}
