using System.Runtime.InteropServices;

namespace Anichron.Tools.Processes;

/// <summary>The process that started this one.</summary>
internal static partial class ParentProcess
{
    /// <summary>Its id, or another process's once it has gone.</summary>
    [LibraryImport("libc", EntryPoint = "getppid")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial int Id();
}
