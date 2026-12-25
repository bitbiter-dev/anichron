using System.Runtime.InteropServices;

namespace Anichron.Worker.Startup;

/// <summary>The uid the process runs as, which decides what it may read and write.</summary>
public delegate uint ProcessUserId();

internal static partial class LinuxUser
{
    [LibraryImport("libc", EntryPoint = "geteuid")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    public static partial uint EffectiveId();
}
