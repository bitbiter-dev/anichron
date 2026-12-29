using Anichron.Tools;
using Anichron.Tools.Processes;
using Anichron.Tools.Terminal;
using System.Runtime.InteropServices;

using var stop = new CancellationTokenSource();
var signal = new StopSignal(stop, TimeProvider.System);
using var term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, signal.Handle);
using var hangUp = PosixSignalRegistration.Create(PosixSignal.SIGHUP, signal.Handle);
using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, signal.Handle);

var seams = new ToolSeams(new ProcessRunner(), Environment.CurrentDirectory, TimeProvider.System, Environment.GetEnvironmentVariable, Console.Out, Console.Error)
{
    Ink = Ink.For(!Console.IsOutputRedirected && !Console.IsErrorRedirected, Environment.GetEnvironmentVariable),
};
return await ToolCommand.RunAsync(args, seams, () => signal.ExitCode, stop.Token);
