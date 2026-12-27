using System.Runtime.InteropServices;

namespace Anichron.Tools.Processes;

/// <summary>What the processes this one started, and theirs, have used.</summary>
internal static partial class ChildProcesses
{
    private const int children = -1;
    private const int longs = 18;

    /// <summary>The processor time of every one that has ended, user and system.</summary>
    public static TimeSpan ProcessorTime()
    {
        var usage = new long[longs];
        _ = Usage(children, usage);
        return Sum(usage);
    }

    /// <summary>The processor time <c>getrusage</c> answers: two <c>timeval</c>s, seconds and microseconds, user then system.</summary>
    /// <param name="usage">The answer. macOS fills only the lower half of a microseconds field.</param>
    internal static TimeSpan Sum(ReadOnlySpan<long> usage)
        => TimeSpan.FromSeconds(usage[0] + usage[2]) + TimeSpan.FromMicroseconds((int)usage[1] + (int)usage[3]);

    [LibraryImport("libc", EntryPoint = "getrusage")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int Usage(int who, [Out] long[] usage);
}
