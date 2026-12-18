using Anichron.Tools;
using Anichron.Tools.HandsOn;
using Anichron.Tools.Land;
using Anichron.Tools.Processes;
using Anichron.Tools.UiMutation;
using System.Runtime.InteropServices;

using var stop = new CancellationTokenSource();
var signal = new StopSignal(stop);
using var term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, signal.Handle);
using var hangUp = PosixSignalRegistration.Create(PosixSignal.SIGHUP, signal.Handle);
using var interrupt = PosixSignalRegistration.Create(PosixSignal.SIGINT, signal.Handle);

var runner = new ProcessRunner();
var worktree = Environment.CurrentDirectory;
var seams = new ToolSeams(
    new GhCli(runner, worktree),
    new GitCli(runner, worktree, Console.Error),
    TimeProvider.System,
    Environment.GetEnvironmentVariable,
    runner,
    worktree,
    Console.Out,
    new UiMutationSeams(new GitRepository(runner, worktree), new ActionsCli(runner, worktree), new UiScripts(runner)),
    new SystemConsole(),
    () => signal.ExitCode,
    Directory.SetCurrentDirectory);
return await ToolCommand.RunAsync(args, seams, Console.Error, stop.Token);
