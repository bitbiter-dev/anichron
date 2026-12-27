using Anichron.API.Endpoints;
using Anichron.Core.Data;
using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;
using Anichron.Infrastructure.Storage;
using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Extensions;
using ArchUnitNET.Fluent;
using System.Text.RegularExpressions;

namespace Anichron.Architecture.Tests.Unit;

public sealed class ArchitectureRulesTests
{
    public static TheoryData<string> RuleNames => [.. ArchitectureRules.All.Select(rule => rule.Name)];

    public static TheoryData<string> FileOpeners => [.. ArchitectureRules.MayOpenByPath];

    private static HashSet<string> Violators(string rule) => Violators(ArchitectureRules.Named(rule).Rule);

    private static HashSet<string> Violators(IArchRule rule)
        => rule.Evaluate(ArchitectureModel.Instance)
            .Where(result => !result.Passed)
            .Select(result => ((IHasName)result.EvaluatedObject).FullName)
            .ToHashSet();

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
