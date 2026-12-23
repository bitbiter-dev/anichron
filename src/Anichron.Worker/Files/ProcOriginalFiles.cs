using Microsoft.Win32.SafeHandles;
using System.Diagnostics.CodeAnalysis;

namespace Anichron.Worker.Files;

internal sealed class ProcOriginalFiles : IOriginalFiles
{
    private const FileShare shared = FileShare.ReadWrite | FileShare.Delete;

    // Stryker disable all
    public OriginalFile? Open(string rootPath, string relativePath)
    {
        var file = new HeldFile(LinuxFiles.OpenForReading(OriginalPath.Of(rootPath, relativePath)));
        string? realPath;
        try
        {
            if (!file.IsRegularFile)
            {
                file.Dispose();
                return null;
            }

            realPath = new FileInfo(file.OwnPath).LinkTarget;
        }
        catch
        {
            file.Dispose();
            throw;
        }

        if (OriginalPath.IsExactly(rootPath, relativePath, realPath))
            return file;

        file.Dispose();
        return null;
    }

    private sealed class HeldFile(SafeFileHandle handle) : OriginalFile
    {
        [SuppressMessage("Major Code Smell", "S3869", Justification = "/proc names a held file by its descriptor; it is read only while the handle is held.")]
        private readonly long descriptor = handle.DangerousGetHandle();

        // Stryker disable all
        public string OwnPath => $"/proc/self/fd/{descriptor}";

        // Stryker disable all
        public bool IsRegularFile => LinuxFiles.IsRegularFile(handle);

        // Stryker disable all
        public override long Length => RandomAccess.GetLength(handle);

        // Stryker disable all
        public override DateTime LastWriteTimeUtc => File.GetLastWriteTimeUtc(handle);

        // Stryker disable all
        public override string ProcessPath => $"/proc/{Environment.ProcessId}/fd/{descriptor}";

        // Stryker disable all
        public override Stream OpenRead() => new FileStream(OwnPath, FileMode.Open, FileAccess.Read, shared);

        // Stryker disable all
        protected override void Dispose(bool disposing) => handle.Dispose();
    }
}
