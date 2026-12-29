using Anichron.API.Security;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Core.Work;
using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Extensions;
using ArchUnitNET.Fluent;
using ArchUnitNET.Fluent.Syntax.Elements.Types;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using static Anichron.Architecture.Tests.Unit.ArchitectureModel;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace Anichron.Architecture.Tests.Unit;

internal sealed record ArchitectureRule(string Name, IArchRule Rule);

internal static class ArchitectureRules
{
    public const string ApiDoesNotUseWorker = "api-does-not-use-worker";
    public const string WorkerDoesNotUseApi = "worker-does-not-use-api";
    public const string LibrariesAreNotWeb = "libraries-are-not-web";
    public const string ApiReadsNoFileSystem = "api-reads-no-file-system";
    public const string ApiReachesDataThroughRepositories = "api-reaches-data-through-repositories";
    public const string OnlyWorkerWritesMedia = "only-worker-writes-media";
    public const string ApiReadsMediaThroughViews = "api-reads-media-through-views";
    public const string AdminReadsNoMedia = "admin-reads-no-media";
    public const string AdminRoutesLiveInAdmin = "admin-routes-live-in-admin";
    public const string ProxiesReachFinalNameOnlyInStagingWriter = "proxies-reach-final-name-only-in-staging-writer";
    public const string WorkerOpensOriginalsOnlyThroughOriginalFiles = "worker-opens-originals-only-through-original-files";
    public const string LoggingIsSourceGenerated = "logging-is-source-generated";
    public const string NoNotImplementedException = "no-not-implemented-exception";
    public const string DomainHasNoDataAnnotations = "domain-has-no-data-annotations";
    public const string DomainUsesNodaTime = "domain-uses-nodatime";
    public const string OnlyWorkQueueInsertsWorkItems = "only-work-queue-inserts-work-items";
    public const string WorkHandlersLiveInWorker = "work-handlers-live-in-worker";
    public const string WorkItemsChangeOnlyThroughQueueOrCancel = "work-items-change-only-through-queue-or-cancel";
    public const string OpenCvStaysInTheMatcher = "opencv-stays-in-the-matcher";
    public const string OnlyWorkerWritesProxyOrphans = "only-worker-writes-proxy-orphans";
    public const string OnlyWorkerWritesWorkerPresence = "only-worker-writes-worker-presence";
    public const string OnlyApiWritesScheduleIntervals = "only-api-writes-schedule-intervals";
    public const string OnlyApiWritesSignInFailures = "only-api-writes-sign-in-failures";
    public const string MagickStaysInItsCodecs = "magick-stays-in-its-codecs";
    public const string MetadataIsReadInOnePlace = "metadata-is-read-in-one-place";
    public const string MetadataIsReadPartByPart = "metadata-is-read-part-by-part";
    public const string OnlyProfileServiceSetsSettings = "only-profile-service-sets-settings";
    public const string OnlySeenInStorageStampsSeen = "only-seen-in-storage-stamps-seen";
    public const string OnlyArrivalStampsArrived = "only-arrival-stamps-arrived";
    public const string OnlyApiWritesLibraryVisits = "only-api-writes-library-visits";
    public const string OnlySecurityReadsThePrincipal = "only-security-reads-the-principal";
    public const string ToolsStandAlone = "tools-stand-alone";
    public const string ToolsStartProcessesOnlyInRunner = "tools-start-processes-only-in-runner";
    public const string ToolsKeepToThemselves = "tools-keep-to-themselves";
    public const string ToolsSharedCodeKnowsNoTool = "tools-shared-code-knows-no-tool";

    private const string Domain = "Anichron.Core.Domain";
    private const string Mappings = "Anichron.Core.Data.Configuration";
    private const string ApiWiring = "Anichron.API.Infrastructure";
    private const string ApiSecurity = "Anichron.API.Security";
    private const string AdminNamed = @"^Anichron\.API\.(.+\.)?I?Admin[^.]*$";
    private const string RequireAdmin = @"Anichron\.API\.Infrastructure\.EndpointResponses::RequireAdmin";
    internal const string AdminMayReach =
        @"^Anichron\.(API\.(Infrastructure|Security|Services|Settings)\..*"
        + @"|API\.Endpoints\.(Admin\.)?(I?Admin\w*|(Create|Patch)AdminUserRequest|(Add)?StorageConfig\w*"
        + @"|Proxy(Deletion|Orphan|Sweep)\w*|(Queue|Set)?Work\w*|KeysetCursors|ServiceProblems)(\+.*)?"
        + @"|Core\.(IGuidFactory|IdentityNormalizer|StoragePath)"
        + @"|Core\.Data\.(IUnitOfWork|UniqueViolations)"
        + @"|Core\.Data\.Repository\.(Keyset(Cursor|Page`1)|I?ProxyOrphan\w*|IInviteRepository|IRefreshTokenRepository"
        + @"|I?SignInFailure\w*|IUserRepository|IUserStorageConfigRepository|(Enabled|Storage)ConfigWithOwner)"
        + @"|Core\.Domain\.(Invite|ProxyDeletionOutcome|RefreshToken|User|UserStorageConfig|WorkItemStatus|WorkKind)"
        + @"|Core\.Work\..*)$";
    private const string AdminNamespace = "Anichron.API.Endpoints.Admin";
    private const string MustChangePasswordRequirement = "Anichron.API.Infrastructure.MustChangePasswordRequirement";
    private const string StagingWriter = "Anichron.Worker.Ingestion.Proxy.ProxyStagingWriter";
    private const string WorkQueue = "Anichron.Core.Work.EfWorkQueue";
    private const string WorkItemReader = "Anichron.Core.Work.EfWorkItemReader";
    private const string WorkItemCanceller = "Anichron.Core.Work.EfWorkItemCanceller";
    private const string ProxyOrphanReader = "Anichron.Core.Data.Repository.EfProxyOrphanReader";
    private const string WorkerPresenceReader = "Anichron.Core.Work.EfWorkerPresenceReader";
    private const string ScheduleIntervalReader = "Anichron.Core.Work.EfWorkScheduleIntervalReader";
    private const string ScheduleIntervalRepository = "Anichron.Core.Work.EfWorkScheduleIntervalRepository";
    private const string SignInFailuresRepository = "Anichron.Core.Data.Repository.EfSignInFailures";
    private const string LibraryReader = "Anichron.Core.Data.Repository.EfLibraryReader";
    private const string LibraryVisitWriter = "Anichron.Core.Data.Repository.EfLibraryVisitWriter";
    private const string ProcessRunner = "Anichron.Tools.Processes.ProcessRunner";
    private const string ProfileService = @"^Anichron\.API\.Services\.ProfileService(\+.*)?$";
    private const string SeenInStorage = @"^Anichron\.Worker\.Ingestion\.SeenInStorage(\+.*)?$";
    private const string Arrival = @"^Anichron\.Worker\.Ingestion\.Arrival(\+.*)?$";
    private const string ThumbnailMatcher = @"^Anichron\.Worker\.Bursts\.OrbThumbnailMatcher(\+.*)?$";
    private const string OriginalFiles = @"^Anichron\.Worker\.Files\.ProcOriginalFiles(\+.*)?$";
    private const string CompactPreviews = @"^Anichron\.Worker\.CompactPreviews\.CompactPreviewHandler(\+.*)?$";
    private const string ImageProxies = @"^Anichron\.Worker\.Ingestion\.Middlewares\.ImageProxyMiddleware(\+.*)?$";
    private const string ProxyRootProbe = @"^Anichron\.Worker\.Startup\.ProxyRootCheck(\+.*)?$";
    private const string ReadsByPath =
        @" (System\.IO\.(Abstractions\.I)?File(Info)?::(Open(?!Write\()|Read|Copy)"
        + @"|System\.IO\.(FileStream|StreamReader)::\.ctor\(System\.String"
        + @"|System\.IO\.Abstractions\.IFileStreamFactory::New\(System\.String"
        + @"|System\.IO\.MemoryMappedFiles\.MemoryMappedFile::CreateFromFile\(System\.String"
        + @"|Anichron\.Worker\.Files\.LinuxFiles::OpenForReading\()";
    private const string FileSystemTypes =
        @"^System\.IO\.(Abstractions\..+|MemoryMappedFiles\..+|(File|Directory)(Info)?|DriveInfo|FileStream"
        + @"|FileSystem(Info|Watcher)|RandomAccess|Enumeration\..+|Compression\.ZipFile(Extensions)?)$"
        + @"|^System\.Formats\.Tar\.TarFile$"
        + @"|^Microsoft\.Extensions\.FileProviders\.PhysicalFileProvider$"
        + @"|^Microsoft\.AspNetCore\.Mvc\.(Physical|Virtual)FileResult$";
    private const string UsesAPath =
        @" (System\.IO\.Stream(Reader|Writer)::\.ctor\(System\.String"
        + @"|System\.IO\.Path::Exists\("
        + @"|System\.Xml\.\S+::(Load|Save|Create)\(System\.String"
        + @"|System\.Xml\.(XmlTextReader|XmlTextWriter|XPath\.XPathDocument)::\.ctor\(System\.String"
        + @"|System\.Formats\.Tar\.(TarWriter::WriteEntry(Async)?\(System\.String|TarEntry::ExtractToFile)"
        + @"|System\.Reflection\.Assembly::(LoadFile|(Unsafe)?LoadFrom)\("
        + @"|System\.Runtime\.Loader\.AssemblyLoadContext::LoadFrom(Assembly|NativeImage)Path\("
        + @"|Microsoft\.AspNetCore\.Http\.(Typed)?Results::(Physical|Virtual)?File\(System\.String"
        + @"|Microsoft\.AspNetCore\.Http\.\S+::SendFileAsync\((Microsoft\.AspNetCore\.Http\.HttpResponse,\s*)?System\.String)";
    private const string PutsAFileAtAPath =
        @" System\.IO\.(Abstractions\.I)?(File|Directory|FileSystem)(Info)?::((Move|Copy|Replace)(To)?|Create(As)?(Symbolic|Hard)Link)\(";
    private const string WritesByPath =
        @" (System\.IO\.(Abstractions\.I)?File(Info)?::(Create(Text)?\(|WriteAll|Append|OpenWrite\()"
        + @"|System\.IO\.StreamWriter::\.ctor\(System\.String)";
    private const string MagickCodecs =
        @"^Anichron\.Worker\.(Ingestion\.Proxy\.(MagickImageDecoder|UprightImage|MagickImageProcessor)|CompactPreviews\.MagickCompactPreviewEncoder)(\+.*)?$";
    private const string MetadataReaders =
        @"^Anichron\.Worker\.Ingestion\.Extraction\.(MediaMetadata|PictureDirectories|ExifFields|HeifAtoms|HeifPrimaryItem|QuickTimeMetadata)(\+.*)?$";
    private const string FormatReaders = @"^MetadataExtractor\.(Formats\..+\.[^.]*(Reader|Handler)|ImageMetadataReader)$";
    private const string ParsesXmp = @" XmpCore\.XmpMetaFactory::Parse";
    private const string WholeFileReaders = @"^MetadataExtractor\.(.+\.)?(?!IJpegSegmentMetadataReader$)[^.]*(MetadataReader|XmpReader)$";

    public static IReadOnlyList<ArchitectureRule> All { get; } =
    [
        new(ApiDoesNotUseWorker,
            Types().That().ResideInAssembly(ApiAssembly)
                .Should().NotDependOnAnyTypesThat().ResideInAssembly(WorkerAssembly)),
        new(WorkerDoesNotUseApi,
            Types().That().ResideInAssembly(WorkerAssembly)
                .Should().NotDependOnAnyTypesThat().ResideInAssembly(ApiAssembly)),
        new(LibrariesAreNotWeb,
            Types().That().ResideInAssembly(CoreAssembly, InfrastructureAssembly, WorkerAssembly)
                .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^Microsoft\.AspNetCore(\..*)?$")),
        new(ApiReadsNoFileSystem, ReadsNoFileSystem(Types().That().ResideInAssembly(ApiAssembly))),
        new(ApiReachesDataThroughRepositories,
            Types().That().ResideInAssembly(ApiAssembly).And().DoNotResideInNamespace(ApiWiring)
                .Should().NotDependOnAny(typeof(AnichronDbContext))),
        new(OnlyWorkerWritesMedia, WritesNoMedia(Types().That().ResideInAssembly(ApiAssembly, InfrastructureAssembly))),
        new(ApiReadsMediaThroughViews, TouchesNoMediaEntity(Types().That().ResideInAssembly(ApiAssembly))),
        new(AdminReadsNoMedia, ReadsNoMedia(ServesAdmins, "serve the admin role")),
        new(AdminRoutesLiveInAdmin,
            Types().That().ResideInAssembly(ApiAssembly)
                .And().FollowCustomPredicate(CallsRequireAdmin, "call RequireAdmin")
                .Should().ResideInNamespace(AdminNamespace)),
        new(ProxiesReachFinalNameOnlyInStagingWriter,
            PutsNoFileAtAPath(Types().That().ResideInAssembly(WorkerAssembly).And().DoNotHaveFullName(StagingWriter))
                .And(WorkerWritesNoFileByPathBeyond(MayWriteByPath))),
        new(WorkerOpensOriginalsOnlyThroughOriginalFiles, WorkerOpensNoFileByPathBeyond(MayOpenByPath)),
        new(LoggingIsSourceGenerated,
            Types().That().ResideInAssembly(ApiAssembly, CoreAssembly, InfrastructureAssembly, WorkerAssembly)
                .Should().NotCallAny(MethodMembers().That().AreDeclaredIn(typeof(LoggerExtensions))
                    .And().HaveNameMatching(@"^Log(Trace|Debug|Information|Warning|Error|Critical)?\("))),
        new(NoNotImplementedException,
            Types().That().ResideInAssembly(ApiAssembly, CoreAssembly, InfrastructureAssembly, WorkerAssembly)
                .Should().NotDependOnAnyTypesThat().HaveFullName(typeof(NotImplementedException).FullName)),
        new(DomainHasNoDataAnnotations, HasNoDataAnnotations(Types().That().ResideInNamespace(Domain))),
        new(DomainUsesNodaTime,
            Types().That().ResideInNamespace(Domain)
                .Should().NotDependOnAny(typeof(DateTime), typeof(DateTimeOffset))),
        new(OnlyWorkQueueInsertsWorkItems,
            Types().That().ResideInAssembly(ApiAssembly, CoreAssembly, InfrastructureAssembly, WorkerAssembly)
                .And().DoNotHaveFullName(WorkQueue)
                .Should().NotCallAny(MethodMembers().That().AreConstructors().And().AreDeclaredIn(typeof(WorkItem)))),
        new(WorkHandlersLiveInWorker,
            Types().That().ImplementInterface(typeof(IWorkHandler<,>))
                .Should().ResideInAssembly(WorkerAssembly)),
        new(WorkItemsChangeOnlyThroughQueueOrCancel,
            Types().That().ResideInAssembly(ApiAssembly, CoreAssembly, InfrastructureAssembly)
                .And().DoNotResideInNamespace(Domain)
                .And().DoNotHaveFullName(typeof(AnichronDbContext).FullName)
                .And().DoNotResideInNamespace(Mappings)
                .And().DoNotHaveFullName(WorkQueue)
                .And().DoNotHaveFullName(WorkItemReader)
                .And().DoNotHaveFullName(WorkItemCanceller)
                .Should().NotDependOnAny(typeof(WorkItem))),
        new(OpenCvStaysInTheMatcher,
            Types().That().ResideInAssembly(ApiAssembly, CoreAssembly, InfrastructureAssembly, WorkerAssembly)
                .And().DoNotHaveFullNameMatching(ThumbnailMatcher)
                .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^OpenCvSharp(\..*)?$")),
        new(OnlyWorkerWritesProxyOrphans,
            Types().That().ResideInAssembly(ApiAssembly, CoreAssembly, InfrastructureAssembly)
                .And().DoNotResideInNamespace(Domain)
                .And().DoNotHaveFullName(typeof(AnichronDbContext).FullName)
                .And().DoNotResideInNamespace(Mappings)
                .And().DoNotHaveFullName(ProxyOrphanReader)
                .Should().NotDependOnAny(typeof(ProxyOrphan))),
        new(OnlyWorkerWritesWorkerPresence,
            Types().That().ResideInAssembly(ApiAssembly, CoreAssembly, InfrastructureAssembly)
                .And().DoNotResideInNamespace(Domain)
                .And().DoNotHaveFullName(typeof(AnichronDbContext).FullName)
                .And().DoNotResideInNamespace(Mappings)
                .And().DoNotHaveFullName(WorkerPresenceReader)
                .Should().NotDependOnAny(typeof(WorkerPresence))),
        new(OnlyApiWritesScheduleIntervals,
            Types().That().ResideInAssembly(WorkerAssembly, CoreAssembly, InfrastructureAssembly)
                .And().DoNotResideInNamespace(Domain)
                .And().DoNotHaveFullName(typeof(AnichronDbContext).FullName)
                .And().DoNotResideInNamespace(Mappings)
                .And().DoNotHaveFullName(ScheduleIntervalReader)
                .And().DoNotHaveFullName(ScheduleIntervalRepository)
                .Should().NotDependOnAny(typeof(WorkScheduleInterval), typeof(IWorkScheduleIntervalRepository))),
        new(OnlyApiWritesSignInFailures,
            Types().That().ResideInAssembly(WorkerAssembly, CoreAssembly, InfrastructureAssembly)
                .And().DoNotResideInNamespace(Domain)
                .And().DoNotHaveFullName(typeof(AnichronDbContext).FullName)
                .And().DoNotResideInNamespace(Mappings)
                .And().DoNotHaveFullName(SignInFailuresRepository)
                .Should().NotDependOnAny(typeof(SignInFailure), typeof(ISignInFailures))),
        new(MagickStaysInItsCodecs,
            Types().That().ResideInAssembly(ApiAssembly, CoreAssembly, InfrastructureAssembly, WorkerAssembly)
                .And().DoNotHaveFullNameMatching(MagickCodecs)
                .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^ImageMagick(\..*)?$")),
        new(MetadataIsReadInOnePlace,
            ReadsNoMetadataFormat(HostTypes().And().DoNotHaveFullNameMatching(MetadataReaders)).And(ParsesNoXmp(HostTypes()))),
        new(MetadataIsReadPartByPart,
            Types().That().ResideInAssembly(ApiAssembly, CoreAssembly, InfrastructureAssembly, WorkerAssembly)
                .Should().NotDependOnAnyTypesThat().HaveFullNameMatching(WholeFileReaders)),
        new(OnlyProfileServiceSetsSettings,
            Types().That().ResideInAssembly(ApiAssembly, CoreAssembly, InfrastructureAssembly, WorkerAssembly)
                .And().DoNotHaveFullNameMatching(ProfileService)
                .Should().NotCallAny(MethodMembers().That().AreDeclaredIn(typeof(User), typeof(IUserSettings))
                    .And().HaveNameMatching(SettingSetters()))),
        new(OnlySeenInStorageStampsSeen,
            Types().That().ResideInAssembly(ApiAssembly, CoreAssembly, InfrastructureAssembly, WorkerAssembly)
                .And().DoNotHaveFullNameMatching(SeenInStorage)
                .Should().NotCallAny(MethodMembers().That().AreDeclaredIn(typeof(MediaAsset))
                    .And().HaveNameMatching(@"^set_(LastSeenInStorage|FileModifiedAt)\("))),
        new(OnlyArrivalStampsArrived,
            Types().That().ResideInAssembly(ApiAssembly, CoreAssembly, InfrastructureAssembly, WorkerAssembly)
                .And().DoNotHaveFullNameMatching(Arrival)
                .Should().NotCallAny(MethodMembers().That().AreDeclaredIn(typeof(MediaAsset))
                    .And().HaveNameMatching(@"^set_ArrivedAt\("))
                .AndShould().NotCallAny(MethodMembers().That().AreConstructors().And().AreDeclaredIn(typeof(ArrivalStamp)))),
        new(OnlyApiWritesLibraryVisits,
            Types().That().ResideInAssembly(WorkerAssembly, CoreAssembly, InfrastructureAssembly)
                .And().DoNotResideInNamespace(Domain)
                .And().DoNotHaveFullName(typeof(AnichronDbContext).FullName)
                .And().DoNotResideInNamespace(Mappings)
                .And().DoNotHaveFullName(LibraryReader)
                .And().DoNotHaveFullName(LibraryVisitWriter)
                .Should().NotDependOnAny(typeof(LibraryVisit), typeof(ILibraryVisitWriter))),
        new(OnlySecurityReadsThePrincipal,
            Types().That().ResideInAssembly(ApiAssembly)
                .And().DoNotResideInNamespace(ApiSecurity)
                .And().DoNotHaveFullName(MustChangePasswordRequirement)
                .Should().NotDependOnAnyTypesThat().ResideInNamespace("System.Security.Claims")
                .AndShould().NotCallAny(MethodMembers().That().AreDeclaredIn(typeof(AccessToken))
                    .And().HaveNameMatching(@"^From\("))),
        new(ToolsStandAlone,
            Types().That().ResideInAssembly(ToolsAssembly)
                .Should().NotDependOnAnyTypesThat().ResideInAssembly(ApiAssembly, CoreAssembly, InfrastructureAssembly, WorkerAssembly)
                .And(Types().That().ResideInAssembly(ApiAssembly, CoreAssembly, InfrastructureAssembly, WorkerAssembly)
                    .Should().NotDependOnAnyTypesThat().ResideInAssembly(ToolsAssembly))),
        new(ToolsStartProcessesOnlyInRunner,
            Types().That().ResideInAssembly(ToolsAssembly).And().DoNotHaveFullName(ProcessRunner)
                .Should().NotDependOnAny(typeof(Process), typeof(ProcessStartInfo))),
        new(ToolsKeepToThemselves, ToolsReachOnlyShared()),
        new(ToolsSharedCodeKnowsNoTool,
            Types().That().ResideInNamespaceMatching($@"^Anichron\.Tools(\.({SharedTools})(\..*)?)?$")
                .And().DoNotHaveFullName("Anichron.Tools.ToolCommand")
                .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching($@"^Anichron\.Tools\.(?!({SharedTools})(\.|$))")
                .And(Types().That().ResideInAssembly(ToolsAssembly).And().HaveFullName("Program")
                    .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching($@"^Anichron\.Tools\.(?!({SharedTools})(\.|$))"))),
    ];

    public static IArchRule ReadsNoFileSystem(GivenTypesConjunction subjects)
        => subjects.Should().NotDependOnAnyTypesThat().HaveFullNameMatching(FileSystemTypes)
            .AndShould().FollowCustomCondition(
                type => CallsNone(type, UsesAPath), "reach no file by path", "reaches a file by path");

    private static GivenTypesConjunction HostTypes()
        => Types().That().ResideInAssembly(ApiAssembly, CoreAssembly, InfrastructureAssembly, WorkerAssembly);

    public static IArchRule ReadsNoMetadataFormat(GivenTypesConjunction subjects)
        => subjects.Should().NotDependOnAnyTypesThat().HaveFullNameMatching(FormatReaders);

    public static IArchRule ParsesNoXmp(GivenTypesConjunction subjects)
        => subjects.Should().FollowCustomCondition(type => CallsNone(type, ParsesXmp), "parse no XMP with XmpCore", "parses XMP with XmpCore");

    public static IArchRule WritesNoMedia(GivenTypesConjunction subjects)
        => subjects.Should().NotDependOnAny(MediaRepositories).AndShould().NotDependOnAny(MediaEntities);

    public static IArchRule TouchesNoMediaEntity(GivenTypesConjunction subjects)
        => subjects.Should().NotDependOnAny(MediaEntities).AndShould().NotDependOnAny(typeof(AssetInteraction));

    private static Type[] MediaRepositories
        => [typeof(IMediaAssetRepository), typeof(IBurstRepository), typeof(IIngestionFailureRepository),
            typeof(EfMediaAssetRepository), typeof(EfBurstRepository), typeof(EfIngestionFailureRepository)];

    private static Type[] MediaEntities
        => [typeof(MediaAsset), typeof(Metadata), typeof(ProxyFile), typeof(Burst), typeof(BurstCheck), typeof(IngestionFailure)];

    public static IArchRule PutsNoFileAtAPath(GivenTypesConjunction subjects)
        => subjects.Should().FollowCustomCondition(
            type => CallsNone(type, PutsAFileAtAPath), "move, copy, replace or link no file or directory",
            "moves, copies, replaces or links a file or directory");

    public static IReadOnlyList<string> MayWriteByPath => [ImageProxies, CompactPreviews, ProxyRootProbe];

    public static IArchRule WritesNoFileByPath(GivenTypesConjunction subjects)
        => subjects.Should().FollowCustomCondition(
            type => CallsNone(type, WritesByPath), "write no file by path", "writes a file by path");

    public static IArchRule WorkerWritesNoFileByPathBeyond(IEnumerable<string> exempt)
        => WritesNoFileByPath(WorkerTypesBeyond(exempt));

    private static GivenTypesConjunction WorkerTypesBeyond(IEnumerable<string> exempt)
        => exempt.Aggregate(
            Types().That().ResideInAssembly(WorkerAssembly),
            (types, name) => types.And().DoNotHaveFullNameMatching(name));

    public static IArchRule HasNoDataAnnotations(GivenTypesConjunction subjects)
        => subjects.Should().NotDependOnAnyTypesThat()
            .ResideInNamespaceMatching(@"^(System\.ComponentModel\.DataAnnotations|Microsoft\.EntityFrameworkCore)(\..*)?$");

    public static IReadOnlyList<string> MayOpenByPath => [OriginalFiles, ThumbnailMatcher, CompactPreviews];

    public static IArchRule WorkerOpensNoFileByPathBeyond(IEnumerable<string> exempt)
        => WorkerTypesBeyond(exempt)
            .Should().FollowCustomCondition(type => CallsNone(type, ReadsByPath), "open no file by path", "opens a file by path");

    public static IArchRule ReadsNoMedia(Func<IType, bool> subjects, string description)
        => Types().That().ResideInAssembly(ApiAssembly)
            .And().FollowCustomPredicate(subjects, description)
            .Should().NotDependOnAny(
                Types().That().HaveFullNameMatching(@"^Anichron\.").And().DoNotHaveFullNameMatching(AdminMayReach));

    public static bool ServesAdmins(IType type) => AdminTypes.Value.Contains(type);

    private static bool CallsRequireAdmin(IType type)
        => type.GetCalledMethods().Any(method => method.FullNameMatches(RequireAdmin));

    private static readonly Lazy<HashSet<IType>> AdminTypes = new(() => AdminTypesAmong([.. Types().That().ResideInAssembly(ApiAssembly).GetObjects(Instance)]));

    public static HashSet<IType> AdminTypesAmong(IReadOnlyCollection<IType> api)
    {
        var found = new HashSet<IType>();
        var next = api.Where(type => type.FullNameMatches(AdminNamed)
            || type.FullName.StartsWith(AdminNamespace + ".", StringComparison.Ordinal)
            || CallsRequireAdmin(type)).ToHashSet();
        while (next.Count > 0)
        {
            found.UnionWith(next);
            var used = next.SelectMany(type => type.Dependencies).Select(dependency => dependency.Target).Intersect(api).ToHashSet();
            next = api.Where(type => used.Contains(type) || type.ImplementedInterfaces.Any(used.Contains))
                .Except(found).ToHashSet();
        }

        return found;
    }

    private static bool CallsNone(IType type, string pattern)
        => !type.GetCalledMethods().Any(method => method.FullNameMatches(pattern));

    private static IArchRule ToolsReachOnlyShared()
        => ToolNamespaces()
            .Select(tool => Types().That().ResideInNamespaceMatching($@"^Anichron\.Tools\.{tool}(\..*)?$")
                .Should().NotDependOnAnyTypesThat()
                .ResideInNamespaceMatching($@"^Anichron\.Tools\.(?!({tool}|{SharedTools})(\.|$))"))
            .Aggregate<IArchRule>((rules, rule) => rules.And(rule));

    private static string SharedTools => "Processes|Done|Stryker|Terminal";

    private static IEnumerable<string> ToolNamespaces()
        => ToolsAssembly.GetTypes()
            .Select(type => type.Namespace?.Split('.'))
            .Where(parts => parts is { Length: > 2 } && parts[1] == "Tools")
            .Select(parts => parts![2])
            .Distinct()
            .Order(StringComparer.Ordinal);

    private static string SettingSetters()
        => $@"^set_({string.Join('|', typeof(IUserSettings).GetProperties().Select(property => property.Name))})\(";

    public static ArchitectureRule Named(string name) => All.Single(rule => rule.Name == name);
}
