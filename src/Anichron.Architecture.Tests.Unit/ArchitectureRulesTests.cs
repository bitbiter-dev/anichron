using Anichron.API.Endpoints;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Infrastructure.Storage;
using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Extensions;
using ArchUnitNET.Fluent;
using ArchUnitNET.Fluent.Syntax.Elements.Types;
using System.Text.RegularExpressions;

namespace Anichron.Architecture.Tests.Unit;

public sealed class ArchitectureRulesTests
{
    public static TheoryData<string> RuleNames => [.. ArchitectureRules.All.Select(rule => rule.Name)];

    public static TheoryData<string> FileOpeners => [.. ArchitectureRules.MayOpenByPath];

    public static TheoryData<string> FileWriters => [.. ArchitectureRules.MayWriteByPath];

    private static HashSet<string> Violators(string rule) => Violators(ArchitectureRules.Named(rule).Rule);

    private static HashSet<string> Violators(IArchRule rule)
        => rule.Evaluate(ArchitectureModel.Instance)
            .Where(result => !result.Passed)
            .Select(result => ((IHasName)result.EvaluatedObject).FullName)
            .ToHashSet();

    private static GivenTypesConjunction Only(Type planted) => ArchRuleDefinition.Types().That().HaveFullName(planted.FullName);

    [Theory]
    [MemberData(nameof(RuleNames))]
    public void Rule_HasNoViolationsBeyondItsExceptions(string rule)
    {
        var unexcused = Violators(rule).Except(ArchitectureExceptions.TypesFor(rule));

        unexcused.Should().BeEmpty(
            "rule '{0}' is broken by these types; fix them, or add an exception linked to the open issue that fixes them",
            rule);
    }

    [Theory]
    [MemberData(nameof(RuleNames))]
    public void EveryException_StillExcusesARealViolation(string rule)
    {
        var stale = ArchitectureExceptions.TypesFor(rule).Except(Violators(rule));

        stale.Should().BeEmpty("these exceptions to rule '{0}' no longer excuse anything; delete them", rule);
    }

    [Fact]
    public void EveryException_NamesAKnownRuleAnIssueAndAReason()
        => ArchitectureExceptions.All.Should().AllSatisfy(exception =>
        {
            RuleNames.Select(row => row.Data).Should().Contain(exception.Rule);
            exception.Issue.Should().BePositive();
            exception.Reason.Should().NotBeNullOrWhiteSpace();
        });

    [Theory]
    [MemberData(nameof(FileOpeners))]
    public void EachTypeThatMayOpenAFileByPath_WouldBreakTheRule(string opener)
        => Violators(ArchitectureRules.WorkerOpensNoFileByPathBeyond([]))
            .Should().Contain(name => Regex.IsMatch(name, opener), "an exemption that excuses nothing hides a rule that matches nothing");

    [Theory]
    [InlineData(typeof(PlantedTypes.TakesTheFileSystem))]
    [InlineData(typeof(PlantedTypes.TakesAFileStreamFactory))]
    [InlineData(typeof(PlantedTypes.ReadsAllText))]
    [InlineData(typeof(PlantedTypes.ConstructsAFileStream))]
    [InlineData(typeof(PlantedTypes.OpensThroughFileInfo))]
    [InlineData(typeof(PlantedTypes.ListsADirectory))]
    [InlineData(typeof(PlantedTypes.MapsAFile))]
    [InlineData(typeof(PlantedTypes.ReadsAPathWithAStreamReader))]
    [InlineData(typeof(PlantedTypes.WritesAPathWithAStreamWriter))]
    [InlineData(typeof(PlantedTypes.ServesAPhysicalFile))]
    [InlineData(typeof(PlantedTypes.ServesAFileByPath))]
    [InlineData(typeof(PlantedTypes.ServesAVirtualFile))]
    [InlineData(typeof(PlantedTypes.SendsAFile))]
    [InlineData(typeof(PlantedTypes.ProvidesADirectory))]
    [InlineData(typeof(PlantedTypes.LoadsAnXmlDocument))]
    [InlineData(typeof(PlantedTypes.ReadsXmlByPath))]
    [InlineData(typeof(PlantedTypes.AsksWhetherAPathExists))]
    [InlineData(typeof(PlantedTypes.ReadsXmlTextByPath))]
    [InlineData(typeof(PlantedTypes.ReadsAnXPathDocument))]
    [InlineData(typeof(PlantedTypes.OpensAZipFile))]
    [InlineData(typeof(PlantedTypes.ZipsAFile))]
    [InlineData(typeof(PlantedTypes.UnpacksATarFile))]
    [InlineData(typeof(PlantedTypes.TarsAFile))]
    [InlineData(typeof(PlantedTypes.UnpacksATarEntry))]
    [InlineData(typeof(PlantedTypes.ReturnsAPhysicalFileResult))]
    [InlineData(typeof(PlantedTypes.ReturnsAVirtualFileResult))]
    [InlineData(typeof(PlantedTypes.LoadsAnAssemblyFile))]
    [InlineData(typeof(PlantedTypes.LoadsAnAssemblyFromAPath))]
    [InlineData(typeof(PlantedTypes.LoadsAnAssemblyIntoAContext))]
    public void ATypeThatReachesFilesItself_BreaksApiReadsNoFileSystem(Type planted)
        => Violators(ArchitectureRules.ReadsNoFileSystem(Only(planted))).Should().Equal(planted.FullName);

    [Theory]
    [InlineData(typeof(PlantedTypes.ReadsAStream))]
    [InlineData(typeof(PlantedTypes.ServesAStream))]
    [InlineData(typeof(PlantedTypes.LoadsXmlFromAStream))]
    [InlineData(typeof(PlantedTypes.ZipsAStream))]
    public void ATypeThatReadsAStreamItIsGiven_KeepsApiReadsNoFileSystem(Type planted)
        => Violators(ArchitectureRules.ReadsNoFileSystem(Only(planted))).Should().BeEmpty();

    [Theory]
    [InlineData(typeof(PlantedTypes.ReadsAWholeFilesMetadata))]
    [InlineData(typeof(PlantedTypes.ReadsAnExifBlock))]
    [InlineData(typeof(PlantedTypes.ReadsPhotoshopBlocks))]
    [InlineData(typeof(PlantedTypes.WalksAQuickTimeFile))]
    [InlineData(typeof(PlantedTypes.HandlesAVideosChunks))]
    public void ATypeThatReadsAMetadataFormat_BreaksMetadataIsReadInOnePlace(Type planted)
        => Violators(ArchitectureRules.ReadsNoMetadataFormat(Only(planted))).Should().Equal(planted.FullName);

    [Theory]
    [InlineData(typeof(PlantedTypes.ParsesAnXmpBuffer))]
    [InlineData(typeof(PlantedTypes.ParsesAnXmpText))]
    public void ATypeThatParsesXmp_BreaksMetadataIsReadInOnePlace(Type planted)
        => Violators(ArchitectureRules.ParsesNoXmp(Only(planted))).Should().Equal(planted.FullName);

    [Fact]
    public void ATypeThatTakesReadMetadata_KeepsMetadataIsReadInOnePlace()
    {
        var planted = Only(typeof(PlantedTypes.TakesReadMetadata));

        Violators(ArchitectureRules.ReadsNoMetadataFormat(planted)).Should().BeEmpty();
        Violators(ArchitectureRules.ParsesNoXmp(planted)).Should().BeEmpty();
    }

    [Theory]
    [InlineData(typeof(PlantedTypes.AddsABurst))]
    [InlineData(typeof(PlantedTypes.TakesTheMediaRepository))]
    [InlineData(typeof(PlantedTypes.TakesTheConcreteMediaRepository))]
    [InlineData(typeof(PlantedTypes.TakesTheConcreteBurstRepository))]
    [InlineData(typeof(PlantedTypes.TakesTheConcreteFailureRepository))]
    [InlineData(typeof(PlantedTypes.DeletesMediaInTheDatabase))]
    [InlineData(typeof(PlantedTypes.DeletesASetOfProxyFiles))]
    public void ATypeThatCanWriteMedia_BreaksOnlyWorkerWritesMedia(Type planted)
        => Violators(ArchitectureRules.WritesNoMedia(Only(planted))).Should().Equal(planted.FullName);

    [Fact]
    public void ATypeThatWritesAnotherTable_KeepsOnlyWorkerWritesMedia()
        => Violators(ArchitectureRules.WritesNoMedia(Only(typeof(PlantedTypes.DeletesInvitesInTheDatabase)))).Should().BeEmpty();

    [Theory]
    [InlineData(typeof(PlantedTypes.AddsABurst))]
    [InlineData(typeof(PlantedTypes.HoldsABurst))]
    [InlineData(typeof(PlantedTypes.HoldsABurstCheck))]
    [InlineData(typeof(PlantedTypes.HoldsAMediaAsset))]
    public void ATypeThatTouchesAMediaEntity_BreaksApiReadsMediaThroughViews(Type planted)
        => Violators(ArchitectureRules.TouchesNoMediaEntity(Only(planted))).Should().Equal(planted.FullName);

    [Theory]
    [InlineData(typeof(PlantedTypes.MovesThroughIFile))]
    [InlineData(typeof(PlantedTypes.MovesThroughIFileInfo))]
    [InlineData(typeof(PlantedTypes.CopiesThroughIFileInfo))]
    [InlineData(typeof(PlantedTypes.MovesThroughFile))]
    [InlineData(typeof(PlantedTypes.ReplacesThroughFileInfo))]
    [InlineData(typeof(PlantedTypes.MovesThroughIDirectory))]
    [InlineData(typeof(PlantedTypes.MovesThroughDirectoryInfo))]
    [InlineData(typeof(PlantedTypes.LinksThroughIFile))]
    [InlineData(typeof(PlantedTypes.LinksThroughIFileInfo))]
    [InlineData(typeof(PlantedTypes.LinksThroughIDirectory))]
    public void ATypeThatMovesCopiesReplacesOrLinksAFile_BreaksProxiesReachFinalNameOnlyInStagingWriter(Type planted)
        => Violators(ArchitectureRules.PutsNoFileAtAPath(Only(planted))).Should().Equal(planted.FullName);

    [Theory]
    [InlineData(typeof(PlantedTypes.WritesThroughIFile))]
    [InlineData(typeof(PlantedTypes.WritesLaterThroughIFile))]
    [InlineData(typeof(PlantedTypes.CreatesThroughIFile))]
    [InlineData(typeof(PlantedTypes.CreatesThroughFileInfo))]
    [InlineData(typeof(PlantedTypes.AppendsThroughFile))]
    [InlineData(typeof(PlantedTypes.OpensToWriteThroughIFileInfo))]
    public void ATypeThatWritesAFileByPath_BreaksProxiesReachFinalNameOnlyInStagingWriter(Type planted)
        => Violators(ArchitectureRules.WritesNoFileByPath(Only(planted))).Should().Equal(planted.FullName);

    [Theory]
    [InlineData(typeof(PlantedTypes.DeletesAFile))]
    [InlineData(typeof(PlantedTypes.CreatesADirectory))]
    public void ATypeThatPutsNoFileAnywhere_KeepsProxiesReachFinalNameOnlyInStagingWriter(Type planted)
        => Violators(ArchitectureRules.PutsNoFileAtAPath(Only(planted)).And(ArchitectureRules.WritesNoFileByPath(Only(planted))))
            .Should().BeEmpty();

    [Theory]
    [MemberData(nameof(FileWriters))]
    public void EachTypeThatMayWriteAFileByPath_WouldBreakTheRule(string writer)
        => Violators(ArchitectureRules.WorkerWritesNoFileByPathBeyond([]))
            .Should().Contain(name => Regex.IsMatch(name, writer), "an exemption that excuses nothing hides a rule that matches nothing");

    [Theory]
    [InlineData(typeof(PlantedTypes.RequiresAProperty))]
    [InlineData(typeof(PlantedTypes.LeavesAPropertyUnmapped))]
    [InlineData(typeof(PlantedTypes.NamesItsTable))]
    [InlineData(typeof(PlantedTypes.IndexesAProperty))]
    [InlineData(typeof(PlantedTypes.LimitsAPropertyToAscii))]
    [InlineData(typeof(PlantedTypes.NamesItsConfiguration))]
    [InlineData(typeof(PlantedTypes.NamesItsGenericConfiguration))]
    public void ATypeWithADataAnnotation_BreaksDomainHasNoDataAnnotations(Type planted)
        => Violators(ArchitectureRules.HasNoDataAnnotations(Only(planted))).Should().Equal(planted.FullName);

    [Theory]
    [InlineData("Anichron.API.Endpoints.Admin.WorkerEndpoints")]
    [InlineData("Anichron.API.Endpoints.Admin.WorkItemEndpoints")]
    [InlineData("Anichron.API.Endpoints.Admin.StorageConfigEndpoints")]
    public void AnEndpointThatRequiresAdmin_ServesAdmins_WhateverItsName(string endpoint)
        => ArchitectureModel.Instance.Types.Where(ArchitectureRules.ServesAdmins).Select(type => type.FullName)
            .Should().Contain(endpoint);

    [Theory]
    [InlineData("Anichron.API.Endpoints.Admin.WorkItemEvents")]
    [InlineData("Anichron.API.Endpoints.Admin.StorageConfigRowReader")]
    public void ATypeInTheAdminFolder_ServesAdmins_WhateverItCalls(string name)
    {
        var alone = ArchitectureModel.Instance.Types.Where(type => type.FullName == name).ToList();

        alone.Should().ContainSingle().Which.GetCalledMethods()
            .Should().NotContain(method => method.FullName.Contains("::RequireAdmin", StringComparison.Ordinal));
        ArchitectureRules.AdminTypesAmong(alone).Should().BeEquivalentTo(alone);
    }

    [Theory]
    [InlineData("Anichron.API.Endpoints.BurstEndpoints")]
    [InlineData("Anichron.API.Endpoints.FlashbackEndpoints")]
    [InlineData("Anichron.API.Endpoints.LibraryEndpoints")]
    [InlineData("Anichron.API.Endpoints.MediaEndpoints")]
    [InlineData("Anichron.API.Endpoints.ProxyEndpoints")]
    public void AnEndpointThatReadsMedia_WouldBreakAdminReadsNoMedia(string endpoint)
        => Violators(ArchitectureRules.ReadsNoMedia(type => !ArchitectureRules.ServesAdmins(type), "serve a user"))
            .Should().Contain(endpoint);

    [Theory]
    [InlineData(typeof(IAssetViewReader))]
    [InlineData(typeof(IAssetSelection))]
    [InlineData(typeof(AssetView))]
    [InlineData(typeof(AssetMedia))]
    [InlineData(typeof(IMediaAssetReadRepository))]
    [InlineData(typeof(OwnedProxy))]
    [InlineData(typeof(IMediaAssetRepository))]
    [InlineData(typeof(IBurstRepository))]
    [InlineData(typeof(IFlashbackReader))]
    [InlineData(typeof(FlashbackDay))]
    [InlineData(typeof(RecentDay))]
    [InlineData(typeof(ILibraryReader))]
    [InlineData(typeof(Library))]
    [InlineData(typeof(ISoftDeletedAssetReader))]
    [InlineData(typeof(SoftDeletedAssetView))]
    [InlineData(typeof(IIngestionFailureRepository))]
    [InlineData(typeof(IAssetInteractionWriter))]
    [InlineData(typeof(ILibraryVisitWriter))]
    [InlineData(typeof(ISeenDayWriter))]
    [InlineData(typeof(AnichronDbContext))]
    [InlineData(typeof(MediaAsset))]
    [InlineData(typeof(Metadata))]
    [InlineData(typeof(ProxyFile))]
    [InlineData(typeof(Burst))]
    [InlineData(typeof(AssetInteraction))]
    [InlineData(typeof(IProxyStore))]
    [InlineData(typeof(IOriginalStore))]
    [InlineData(typeof(AssetDto))]
    [InlineData(typeof(ListedAssetDto))]
    [InlineData(typeof(AssetProxyUrls))]
    [InlineData(typeof(AssetBurstDto))]
    [InlineData(typeof(HiddenAssetDto))]
    [InlineData(typeof(UndatedAssetDto))]
    [InlineData(typeof(SoftDeletedAssetDto))]
    [InlineData(typeof(FlashbackYearDto))]
    [InlineData(typeof(RecentDayDto))]
    [InlineData(typeof(ShelfDto))]
    [InlineData(typeof(HiddenAssetsPageDto))]
    [InlineData(typeof(UndatedAssetsPageDto))]
    [InlineData(typeof(SoftDeletedAssetsPageDto))]
    [InlineData(typeof(OnThisDayDto))]
    [InlineData(typeof(RecentDaysDto))]
    [InlineData(typeof(LibraryDto))]
    public void AnAdminEndpoint_MayNotReachMedia(Type media)
        => media.FullName.Should().NotMatchRegex(ArchitectureRules.AdminMayReach);
}
