using Anichron.Core;
using Anichron.Core.Domain;
using System.IO.Abstractions;

namespace Anichron.Worker.Ingestion.Proxy;

/// <summary>Deletes a proxy file no row references, then its content folder once that is empty, never a shard folder.</summary>
/// <param name="references">Knows the paths rows reference.</param>
/// <param name="directories">Names a file's content folder.</param>
/// <param name="fileSystem">Holds the proxy root.</param>
/// <param name="logger">Logs what could not be removed.</param>
internal sealed partial class ProxyFileRemover(
    IProxyReferences references,
    IProxyDirectoryStrategy directories,
    IFileSystem fileSystem,
    ILogger<ProxyFileRemover> logger)
{
    /// <summary>Deletes the file unless a row references it, then its emptied content folder.</summary>
    /// <param name="proxyPath">The file's path relative to the proxy root.</param>
    /// <param name="expected">What the file must still be, or null to delete it whatever it is.</param>
    /// <param name="ct">Cancels the reference check.</param>
    /// <returns><see cref="ProxyDeletionOutcome.Failed"/>, logged, when the path leaves the proxy root or the file could not be deleted.</returns>
    public async Task<ProxyDeletionOutcome> RemoveAsync(string proxyPath, ProxyFileStamp? expected, CancellationToken ct)
    {
        if (StoragePath.ResolveProxy(proxyPath) is not { } file)
        {
            Log.FileOutsideRoot(logger, proxyPath);
            return ProxyDeletionOutcome.Failed;
        }

        if (await references.IsReferencedAsync(proxyPath, ct))
            return ProxyDeletionOutcome.SkippedReferenced;

        var outcome = Delete(proxyPath, file, expected);
        if (outcome is ProxyDeletionOutcome.Deleted or ProxyDeletionOutcome.Missing)
            RemoveContentDirectoryIfEmpty(proxyPath);
        return outcome;
    }

    private ProxyDeletionOutcome Delete(string proxyPath, string file, ProxyFileStamp? expected)
    {
        try
        {
            if (!fileSystem.File.Exists(file))
                return ProxyDeletionOutcome.Missing;
            if (expected is { } stamp && ProxyFileStamp.Of(fileSystem.FileInfo.New(file)) != stamp)
                return ProxyDeletionOutcome.SkippedChanged;

            fileSystem.File.Delete(file);
            return ProxyDeletionOutcome.Deleted;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.DeleteFailed(logger, proxyPath, ex);
            return ProxyDeletionOutcome.Failed;
        }
    }

    private void RemoveContentDirectoryIfEmpty(string proxyPath)
    {
        if (directories.ContentDirectoryOf(proxyPath) is not { } content)
            return;
        if (StoragePath.ResolveProxy(content) is not { } directory)
        {
            Log.DirectoryOutsideRoot(logger, content);
            return;
        }

        try
        {
            if (!fileSystem.Directory.EnumerateFileSystemEntries(directory).Any())
                fileSystem.Directory.Delete(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.DirectoryKept(logger, directory, ex);
        }
    }

    private static partial class Log
    {
        [LoggerMessage(Level = LogLevel.Warning, Message = "Did not delete proxy file {ProxyPath}: it resolves outside the proxy root.")]
        public static partial void FileOutsideRoot(ILogger logger, string proxyPath);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Could not delete proxy file {ProxyPath}.")]
        public static partial void DeleteFailed(ILogger logger, string proxyPath, Exception ex);

        [LoggerMessage(Level = LogLevel.Warning, Message = "Kept proxy directory {Directory}: it resolves outside the proxy root.")]
        public static partial void DirectoryOutsideRoot(ILogger logger, string directory);

        [LoggerMessage(Level = LogLevel.Debug, Message = "Kept proxy directory {Directory}: it could not be removed.")]
        public static partial void DirectoryKept(ILogger logger, string directory, Exception ex);
    }
}
