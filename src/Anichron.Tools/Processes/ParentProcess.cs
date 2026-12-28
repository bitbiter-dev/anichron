using System.Runtime.InteropServices;

namespace Anichron.Tools.Processes;

/// <summary>The process that started this one.</summary>
internal static partial class ParentProcess
{
    /// <summary>Whether the process that is the parent now has gone, at each call.</summary>
    public static Func<bool> WatchGone()
    {
        var parent = Id();
        return () => Id() != parent;
    }

    /// <summary>Its id, or another process's once it has gone.</summary>
    [LibraryImport("libc", EntryPoint = "getppid")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int Id();
}
