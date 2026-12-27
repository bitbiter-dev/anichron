using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.IO.Abstractions;
using System.IO.MemoryMappedFiles;

namespace Anichron.Architecture.Tests.Unit;

internal static class PlantedViolations
{
    internal sealed class TakesTheFileSystem(IFileSystem files)
    {
        public bool Has(string path) => files.File.Exists(path);
    }

    internal sealed class TakesAFileStreamFactory(IFileStreamFactory streams)
    {
        public Stream Open(string path) => streams.New(path, FileMode.Open);
    }

    internal static class ReadsAllText
    {
        public static string Read(string path) => File.ReadAllText(path);
    }

    internal static class ConstructsAFileStream
    {
        public static Stream Open(string path) => new FileStream(path, FileMode.Open);
    }

    internal static class OpensThroughFileInfo
    {
        public static Stream Open(string path) => new FileInfo(path).OpenRead();
    }

    internal static class ListsADirectory
    {
        public static string[] List(string path) => Directory.GetFiles(path);
    }

    internal static class MapsAFile
    {
        public static MemoryMappedFile Map(string path) => MemoryMappedFile.CreateFromFile(path);
    }

    internal static class ReadsAPathWithAStreamReader
    {
        public static StreamReader Open(string path) => new(path);
    }

    internal static class WritesAPathWithAStreamWriter
    {
        public static StreamWriter Open(string path) => new(path);
    }

    internal static class ReadsAStream
    {
        public static string Read(Stream stream)
        {
            using var reader = new StreamReader(stream);
            return Path.GetFileName(reader.ReadToEnd());
        }
    }

    internal sealed class AddsABurst(IBurstRepository bursts)
    {
        public void Add(Burst burst) => bursts.Add(burst);
    }

    internal sealed class TakesTheBurstRepository(IBurstRepository bursts)
    {
        public Task<int> DeleteAsync(CancellationToken ct) => bursts.DeleteMemberlessAsync(ct);
    }

    internal sealed class TakesTheMediaRepository(IMediaAssetRepository media)
    {
        public IMediaAssetRepository Media => media;
    }

    internal sealed class HoldsABurst
    {
        public Burst? Burst { get; init; }
    }

    internal sealed class HoldsABurstCheck
    {
        public BurstCheck? Check { get; init; }
    }

    internal sealed class HoldsAMediaAsset
    {
        public MediaAsset? Asset { get; init; }
    }

    internal static class MovesThroughIFile
    {
        public static void Move(IFile file, string from, string to) => file.Move(from, to);
    }

    internal static class MovesThroughIFileInfo
    {
        public static void Move(IFileInfo file, string to) => file.MoveTo(to);
    }

    internal static class CopiesThroughIFileInfo
    {
        public static void Copy(IFileInfo file, string to) => file.CopyTo(to);
    }

    internal static class MovesThroughFile
    {
        public static void Move(string from, string to) => File.Move(from, to);
    }

    internal static class ReplacesThroughFileInfo
    {
        public static void Replace(FileInfo file, string to) => file.Replace(to, null);
    }

    internal static class MovesThroughIDirectory
    {
        public static void Move(IDirectory directory, string from, string to) => directory.Move(from, to);
    }

    internal static class MovesThroughDirectoryInfo
    {
        public static void Move(DirectoryInfo directory, string to) => directory.MoveTo(to);
    }

    internal static class DeletesAFile
    {
        public static void Delete(IFile file, string path) => file.Delete(path);
    }

    internal sealed class RequiresAProperty
    {
        [Required]
        public string? Name { get; init; }
    }

    internal sealed class LeavesAPropertyUnmapped
    {
        [NotMapped]
        public string? Name { get; init; }
    }

    [Table("Planted")]
    internal sealed class NamesItsTable;
}
