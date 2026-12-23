using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace Anichron.Worker.Files;

/// <summary>The Linux calls .NET does not offer: an open that never waits, and a file's type.</summary>
internal static partial class LinuxFiles
{
    private const int readOnlyNonBlocking = 0x800 | 0x100 | 0x80000;
    private const int emptyPath = 0x1000;
    private const uint typeOnly = 0x1;

    [StructLayout(LayoutKind.Sequential, Size = 256)]
    private struct Statx
    {
        public uint Mask;
        public uint BlockSize;
        public ulong Attributes;
        public uint Links;
        public uint User;
        public uint Group;
        public ushort Mode;
    }

    [LibraryImport("libc", EntryPoint = "open", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int NativeOpen(string path, int flags);

    [LibraryImport("libc", EntryPoint = "statx", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static partial int NativeStatx(SafeFileHandle directory, string path, int flags, uint mask, out Statx status);

    // Stryker disable all
    /// <summary>Opens a path for reading without waiting on what it names.</summary>
    /// <param name="path">The path.</param>
    /// <exception cref="FileNotFoundException">Nothing is at the path.</exception>
    /// <exception cref="DirectoryNotFoundException">A folder on the path is not a folder.</exception>
    /// <exception cref="UnauthorizedAccessException">The Worker may not read it.</exception>
    /// <exception cref="IOException">Any other failure.</exception>
    public static SafeFileHandle OpenForReading(string path)
    {
        var descriptor = NativeOpen(path, readOnlyNonBlocking);
        if (descriptor < 0)
        {
            var error = Marshal.GetLastPInvokeError();
            throw LinuxFileCodes.ErrorOf(error, path, Marshal.GetPInvokeErrorMessage(error));
        }

        return new SafeFileHandle(descriptor, ownsHandle: true);
    }

    // Stryker disable all
    /// <summary>Whether an open file is a regular file.</summary>
    /// <param name="handle">The open file.</param>
    /// <exception cref="IOException">The type cannot be read.</exception>
    public static bool IsRegularFile(SafeFileHandle handle)
    {
        if (NativeStatx(handle, string.Empty, emptyPath, typeOnly, out var status) != 0)
            throw new IOException(Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError()));
        return LinuxFileCodes.IsRegularFile(status.Mode);
    }
}
