namespace Anichron.Worker.Work;

/// <summary>Ends the process with the exit code, whatever is still running in it.</summary>
/// <param name="exitCode">The process's exit code.</param>
public delegate void ProcessExit(int exitCode);
