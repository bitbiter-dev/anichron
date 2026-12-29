using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using MetadataExtractor.Formats.Avi;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Photoshop;
using MetadataExtractor.Formats.QuickTime;
using MetadataExtractor.Formats.Xmp;
using MetadataExtractor.IO;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.FileProviders;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using System.Formats.Tar;
using System.IO.Abstractions;
using System.IO.Compression;
using System.IO.MemoryMappedFiles;
using System.Reflection;
using System.Runtime.Loader;
using System.Xml;
using System.Xml.Linq;
using System.Xml.XPath;
using XmpCore;
using IFileInfo = System.IO.Abstractions.IFileInfo;

namespace Anichron.Architecture.Tests.Unit;

internal static class PlantedTypes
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

    internal static class ServesAPhysicalFile
    {
        public static PhysicalFileHttpResult Serve(string path) => TypedResults.PhysicalFile(path);
    }

    internal static class ServesAFileByPath
    {
        public static IResult Serve(string path) => Results.File(path);
    }

    internal static class ServesAVirtualFile
    {
        public static VirtualFileHttpResult Serve(string path) => TypedResults.VirtualFile(path);
    }

    internal static class SendsAFile
    {
        public static Task SendAsync(HttpResponse response, string path) => response.SendFileAsync(path);
    }

    internal static class ProvidesADirectory
    {
        public static object Provide(string path) => new PhysicalFileProvider(path);
    }

    internal static class LoadsAnXmlDocument
    {
        public static XDocument Load(string path) => XDocument.Load(path);
    }

    internal static class ReadsXmlByPath
    {
        public static XmlReader Open(string path) => XmlReader.Create(path);
    }

    internal static class ReadsXmlTextByPath
    {
        public static XmlTextReader Open(string path) => new(path);
    }

    internal static class ReadsAnXPathDocument
    {
#pragma warning disable CA5372 // The rule must catch the overload that takes a path.
        public static XPathDocument Open(string path) => new(path);
#pragma warning restore CA5372
    }

    internal static class OpensAZipFile
    {
        public static ZipArchive Open(string path) => ZipFile.OpenRead(path);
    }

    internal static class ZipsAFile
    {
        public static ZipArchiveEntry Add(ZipArchive archive, string path) => archive.CreateEntryFromFile(path, "a");
    }

    internal static class UnpacksATarFile
    {
        public static void Unpack(string path, string folder) => TarFile.ExtractToDirectory(path, folder, overwriteFiles: false);
    }

    internal static class TarsAFile
    {
        public static void Add(TarWriter archive, string path) => archive.WriteEntry(path, "a");
    }

    internal static class UnpacksATarEntry
    {
        public static void Unpack(TarEntry entry, string path) => entry.ExtractToFile(path, overwrite: false);
    }

    internal static class ReturnsAPhysicalFileResult
    {
        public static ActionResult Serve(string path) => new PhysicalFileResult(path, "image/webp");
    }

    internal static class ReturnsAVirtualFileResult
    {
        public static ActionResult Serve(string path) => new VirtualFileResult(path, "image/webp");
    }

    internal static class LoadsAnAssemblyFile
    {
        public static Assembly Load(string path) => Assembly.LoadFile(path);
    }

    internal static class LoadsAnAssemblyFromAPath
    {
        public static Assembly Load(string path) => Assembly.LoadFrom(path);
    }

    internal static class LoadsAnAssemblyIntoAContext
    {
        public static Assembly Load(string path) => AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
    }

    internal static class ZipsAStream
    {
        public static ZipArchive Open(Stream stream) => new(stream);
    }

    internal static class AsksWhetherAPathExists
    {
        public static bool Has(string path) => Path.Exists(path);
    }

    internal static class ServesAStream
    {
        public static IResult Serve(Stream stream) => Results.File(stream, "image/webp");
    }

    internal static class LoadsXmlFromAStream
    {
        public static XDocument Load(Stream stream) => XDocument.Load(stream);
    }

    internal static class ReadsAWholeFilesMetadata
    {
        public static int Read(Stream stream) => MetadataExtractor.ImageMetadataReader.ReadMetadata(stream).Count;
    }

    internal static class ReadsAnExifBlock
    {
        public static int Read(byte[] exif) => new ExifReader().Extract(new ByteArrayReader(exif), 0).Count;
    }

    internal static class ReadsPhotoshopBlocks
    {
        public static int Read(byte[] blocks) => new PhotoshopReader().Extract(new SequentialByteArrayReader(blocks), blocks.Length).Count;
    }

    internal static class WalksAQuickTimeFile
    {
        public static void Read(Stream stream) => QuickTimeReader.ProcessAtoms(stream, _ => { });
    }

    internal static class HandlesAVideosChunks
    {
        public static object Handler() => new AviRiffHandler([]);
    }

    internal static class ParsesAnXmpBuffer
    {
        public static IXmpMeta Read(byte[] xmp) => XmpMetaFactory.ParseFromBuffer(xmp);
    }

    internal static class ParsesAnXmpText
    {
        public static IXmpMeta Read(string xmp) => XmpMetaFactory.ParseFromString(xmp);
    }

    internal static class TakesReadMetadata
    {
        public static string? Date(XmpDirectory xmp)
        {
            var copy = XmpMetaFactory.Create();
            copy.SetProperty(XmpConstants.NsPhotoshop, "DateCreated", xmp.XmpMeta?.GetPropertyString(XmpConstants.NsPhotoshop, "DateCreated"));
            return copy.GetPropertyString(XmpConstants.NsPhotoshop, "DateCreated");
        }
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

    internal sealed class TakesTheMediaRepository(IMediaAssetRepository media)
    {
        public IMediaAssetRepository Media => media;
    }

    internal sealed class TakesTheConcreteMediaRepository(EfMediaAssetRepository media)
    {
        public EfMediaAssetRepository Media => media;
    }

    internal sealed class TakesTheConcreteBurstRepository(EfBurstRepository bursts)
    {
        public EfBurstRepository Bursts => bursts;
    }

    internal sealed class TakesTheConcreteFailureRepository(EfIngestionFailureRepository failures)
    {
        public EfIngestionFailureRepository Failures => failures;
    }

    internal static class DeletesMediaInTheDatabase
    {
        public static Task DeleteAsync(AnichronDbContext db) => db.MediaAssets.ExecuteDeleteAsync();
    }

    internal static class DeletesASetOfProxyFiles
    {
        public static async Task<bool> DeleteAsync(AnichronDbContext db)
            => await db.Set<ProxyFile>().ExecuteDeleteAsync() > 0;
    }

    internal static class DeletesInvitesInTheDatabase
    {
        public static Task DeleteAsync(AnichronDbContext db) => db.Invites.ExecuteDeleteAsync();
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

    internal static class WritesThroughIFile
    {
        public static void Write(IFile file, string path, byte[] bytes) => file.WriteAllBytes(path, bytes);
    }

    internal static class WritesLaterThroughIFile
    {
        public static async Task<int> WriteAsync(IFile file, string path, byte[] bytes)
        {
            await file.WriteAllBytesAsync(path, bytes);
            return bytes.Length;
        }
    }

    internal static class CreatesThroughIFile
    {
        public static Stream Create(IFile file, string path) => file.Create(path);
    }

    internal static class CreatesThroughFileInfo
    {
        public static Stream Create(FileInfo file) => file.Create();
    }

    internal static class AppendsThroughFile
    {
        public static void Append(string path, string text) => File.AppendAllText(path, text);
    }

    internal static class OpensToWriteThroughIFileInfo
    {
        public static Stream Open(IFileInfo file) => file.OpenWrite();
    }

    internal static class LinksThroughIFile
    {
        public static void Link(IFile file, string path, string target) => file.CreateSymbolicLink(path, target);
    }

    internal static class LinksThroughIFileInfo
    {
        public static void Link(IFileInfo file, string target) => file.CreateAsSymbolicLink(target);
    }

    internal static class LinksThroughIDirectory
    {
        public static void Link(IDirectory directory, string path, string target) => directory.CreateSymbolicLink(path, target);
    }

    internal static class CreatesADirectory
    {
        public static void Create(IDirectory directory, string path) => directory.CreateDirectory(path);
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

    [Index(nameof(Name))]
    internal sealed class IndexesAProperty
    {
        public string? Name { get; init; }
    }

    internal sealed class LimitsAPropertyToAscii
    {
        [Unicode(false)]
        public string? Name { get; init; }
    }

    [EntityTypeConfiguration(typeof(ConfigurationOfItsOwn))]
    internal sealed class NamesItsConfiguration;

    [EntityTypeConfiguration<ConfigurationOfAnother, NamesItsGenericConfiguration>]
    internal sealed class NamesItsGenericConfiguration;

    internal sealed class ConfigurationOfItsOwn : IEntityTypeConfiguration<NamesItsConfiguration>
    {
        public void Configure(EntityTypeBuilder<NamesItsConfiguration> builder) => builder.HasNoKey();
    }

    internal sealed class ConfigurationOfAnother : IEntityTypeConfiguration<NamesItsGenericConfiguration>
    {
        public void Configure(EntityTypeBuilder<NamesItsGenericConfiguration> builder) => builder.HasNoKey();
    }
}
